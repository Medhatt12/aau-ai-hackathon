import { HttpClient, HttpContext } from '@angular/common/http';
import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { Observable, Subject } from 'rxjs';
import { ApiPaths, Booking, RoomStatus } from '../../contracts/rest-spacepulse-api-v1';
import {
  MyBookingChangedMessage,
  RoomStatusChangedMessage,
  RoomStatusHubMethods,
} from '../../contracts/signalr-room-status-v1';
import { SESSION_PROBE } from '../http/api.interceptor';
import { TimersService } from '../settings/timers.service';
import { HUB_CONNECTION_FACTORY, HubConnectionLike, reconnectDelay } from './hub-connection';

export type HubState = 'idle' | 'connecting' | 'connected' | 'reconnecting' | 'disconnected';

/** Lost (or never connected) for this long ⇒ "Live updates paused" (contract C4, US-009-AC5). */
export const PAUSE_AFTER_MS = 10_000;

export interface HubConnectedEvent {
  /** `true` when the connection had been established before in this session (a reconnect). */
  readonly reconnect: boolean;
}

/**
 * The app-wide `signalr:room-status@v1` connection — one per tab, shared by the live board and My bookings
 * (live-status-board v2 §8). Started by the signed-in shell, stopped on sign-out (feat-003-004 design §10).
 *
 * - Reconnects forever (0, 2, 5, 10, 10 … s) — automatic reconnect plus a restart loop after `onclose` or a
 *   failed start (design §6.4.2).
 * - `paused` turns true 10 s after the connection was lost or while it has never connected (C4); it is the
 *   only signal pages use for "Live updates paused"; separate from API reachability (ConnectionService).
 * - `connected$` fires on every (re)connect; consumers resync from REST (C1).
 * - Payloads are shape-checked; malformed messages and unknown methods are ignored (C6).
 * - From the 2nd failed (re)connect attempt of an outage, one `GET /auth/me` session probe runs through the
 *   normal API interceptor (at most once per outage): the browser hides the WebSocket upgrade's 401, so an
 *   expired session would otherwise retry forever instead of reaching the sign-in flow (review F02).
 */
@Injectable({ providedIn: 'root' })
export class LiveHub {
  private readonly factory = inject(HUB_CONNECTION_FACTORY);
  private readonly timers = inject(TimersService);
  private readonly http = inject(HttpClient);

  private readonly stateSignal = signal<HubState>('idle');
  private readonly pausedSignal = signal(false);
  private readonly everConnectedSignal = signal(false);

  readonly state = this.stateSignal.asReadonly();
  readonly paused = this.pausedSignal.asReadonly();
  /** The connection has been established at least once since `start()`. */
  readonly everConnected = this.everConnectedSignal.asReadonly();

  private readonly roomStatusSubject = new Subject<RoomStatusChangedMessage>();
  private readonly myBookingSubject = new Subject<MyBookingChangedMessage>();
  private readonly connectedSubject = new Subject<HubConnectedEvent>();
  readonly roomStatus$: Observable<RoomStatusChangedMessage> = this.roomStatusSubject.asObservable();
  readonly myBooking$: Observable<MyBookingChangedMessage> = this.myBookingSubject.asObservable();
  readonly connected$: Observable<HubConnectedEvent> = this.connectedSubject.asObservable();

  private connection: HubConnectionLike | null = null;
  private running = false;
  private generation = 0;
  private restartAttempts = 0;
  /** Failed start / reconnect attempts in the current outage (reset on connect). */
  private failedAttempts = 0;
  private sessionProbed = false;
  private pauseTimer: ReturnType<typeof setTimeout> | undefined;
  private restartTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  /** Idempotent. */
  start(): void {
    if (this.running) return;
    this.running = true;
    this.restartAttempts = 0;
    const gen = ++this.generation;
    this.stateSignal.set('connecting');
    this.armPause();
    this.factory({
      onReconnectRetry: (previousRetryCount) => {
        if (previousRetryCount >= 1) this.guard(gen, () => this.onAttemptFailed());
      },
    }).then(
      (connection) => {
        if (gen !== this.generation) {
          void connection.stop().catch(() => undefined);
          return;
        }
        this.connection = connection;
        this.wire(connection, gen);
        this.tryStart(gen);
      },
      () =>
        this.guard(gen, () => {
          this.onAttemptFailed();
          this.onLost('disconnected', true);
        }),
    );
  }

  /** Stops the connection (sign-out, shell destroyed). Safe to call repeatedly. */
  stop(): void {
    this.running = false;
    this.generation++;
    clearTimeout(this.pauseTimer);
    clearTimeout(this.restartTimer);
    this.pauseTimer = undefined;
    this.failedAttempts = 0;
    this.sessionProbed = false;
    const connection = this.connection;
    this.connection = null;
    this.stateSignal.set('idle');
    this.pausedSignal.set(false);
    this.everConnectedSignal.set(false);
    if (connection) void connection.stop().catch(() => undefined);
  }

  private wire(connection: HubConnectionLike, gen: number): void {
    connection.on(RoomStatusHubMethods.roomStatusChanged, (payload: unknown) =>
      this.guard(gen, () => {
        if (isRoomStatus(payload)) this.roomStatusSubject.next(payload as RoomStatusChangedMessage);
      }),
    );
    connection.on(RoomStatusHubMethods.myBookingChanged, (payload: unknown) =>
      this.guard(gen, () => {
        if (isMyBookingChanged(payload)) this.myBookingSubject.next(payload);
      }),
    );
    connection.on(RoomStatusHubMethods.settingsChanged, (payload: unknown) =>
      this.guard(gen, () => this.timers.apply(payload)),
    );
    connection.onreconnecting(() => this.guard(gen, () => this.onLost('reconnecting', false)));
    connection.onreconnected(() => this.guard(gen, () => this.onConnected()));
    connection.onclose(() => this.guard(gen, () => this.onLost('disconnected', true)));
  }

  private tryStart(gen: number): void {
    const connection = this.connection;
    if (!connection) return;
    connection.start().then(
      () => this.guard(gen, () => this.onConnected()),
      () =>
        this.guard(gen, () => {
          this.onAttemptFailed();
          this.onLost('disconnected', true);
        }),
    );
  }

  private onConnected(): void {
    clearTimeout(this.pauseTimer);
    clearTimeout(this.restartTimer);
    this.pauseTimer = undefined;
    this.restartAttempts = 0;
    this.failedAttempts = 0;
    this.sessionProbed = false;
    const reconnect = this.everConnectedSignal();
    this.stateSignal.set('connected');
    this.everConnectedSignal.set(true);
    this.pausedSignal.set(false);
    this.connectedSubject.next({ reconnect });
  }

  private onLost(state: 'reconnecting' | 'disconnected', restart: boolean): void {
    this.stateSignal.set(state);
    this.armPause();
    if (restart) this.scheduleRestart();
  }

  /**
   * The 2nd failed attempt of an outage triggers one session probe. Its 401 runs the interceptor's sign-in flow
   * (the shell is destroyed, which stops this hub); any other result is ignored — reconnecting continues.
   */
  private onAttemptFailed(): void {
    this.failedAttempts++;
    if (this.failedAttempts < 2 || this.sessionProbed) return;
    this.sessionProbed = true;
    this.http
      .get(ApiPaths.me, { context: new HttpContext().set(SESSION_PROBE, true) })
      .subscribe({ error: () => undefined });
  }

  /** The 10 s are measured from the first loss event of an outage (board §8). */
  private armPause(): void {
    if (this.pauseTimer !== undefined || this.pausedSignal()) return;
    this.pauseTimer = setTimeout(() => {
      this.pauseTimer = undefined;
      if (this.running && this.stateSignal() !== 'connected') this.pausedSignal.set(true);
    }, PAUSE_AFTER_MS);
  }

  private scheduleRestart(): void {
    if (!this.running) return;
    clearTimeout(this.restartTimer);
    const gen = this.generation;
    const delay = reconnectDelay(this.restartAttempts++);
    this.restartTimer = setTimeout(() => {
      if (gen !== this.generation) return;
      if (this.connection) this.tryStart(gen);
      else {
        // The factory itself failed (e.g. lazy chunk not loadable): start over.
        this.running = false;
        this.start();
      }
    }, delay);
  }

  private guard(gen: number, action: () => void): void {
    if (gen === this.generation && this.running) action();
  }
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

/** Minimal structural check of a `RoomStatus` (contract §2.1); deeper values are rendered defensively. */
export function isRoomStatus(value: unknown): value is RoomStatus {
  return (
    isObject(value) &&
    typeof value['roomId'] === 'string' &&
    typeof value['name'] === 'string' &&
    typeof value['sequence'] === 'number' &&
    Number.isFinite(value['sequence']) &&
    isObject(value['booking']) &&
    isObject(value['occupancy'])
  );
}

export function isBooking(value: unknown): value is Booking {
  return (
    isObject(value) &&
    typeof value['bookingId'] === 'string' &&
    typeof value['roomId'] === 'string' &&
    typeof value['startUtc'] === 'string' &&
    typeof value['endUtc'] === 'string' &&
    typeof value['status'] === 'string' &&
    Array.isArray(value['flags']) &&
    isObject(value['checkInWindow'])
  );
}

function isMyBookingChanged(value: unknown): value is MyBookingChangedMessage {
  return isObject(value) && typeof value['reason'] === 'string' && isBooking(value['booking']);
}
