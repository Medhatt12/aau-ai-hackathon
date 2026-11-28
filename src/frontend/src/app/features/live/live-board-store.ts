import { computed, DestroyRef, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, map, Observable, of, Subject, switchMap } from 'rxjs';
import { RoomStatus, RoomStatusSnapshot } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { ApiError, asApiError } from '../../core/http/api-error';
import { LiveHub } from '../../core/realtime/live-hub';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { applyRoom, applySnapshot, RoomMap, sortedRooms } from './board';

/** Stale rule re-evaluation and "data as of" refresh (board §5.2, §8). */
export const BOARD_TICK_MS = 5_000;
/** At most one visual update per tile per second, latest wins (board §10). */
export const TILE_THROTTLE_MS = 1_000;
/** "Live updates restored." auto-hides (board §8). */
export const RESTORED_HIDE_MS = 5_000;
const MAX_BUFFER = 500;

export type BoardLoadState = 'loading' | 'ready' | 'error';
export type BoardBanner = 'none' | 'paused' | 'restored';
/** `retry` / `resync-retry` are user-initiated ("Try again"): their failures are announced (PageAlert rule). */
export type BoardLoadMode = 'initial' | 'retry' | 'resync' | 'resync-retry';
type Outcome = { readonly ok: true; readonly snapshot: RoomStatusSnapshot } | { readonly ok: false; readonly error: ApiError };

/**
 * Live board state (component-scoped). Implements the contract client obligations (signalr-room-status-v1 §3,
 * feat-003-004 design §6.4): pushes are buffered while an R4 snapshot is in flight and applied afterwards when
 * newer (C1/C2); R4 is repeated on every hub (re)connect; whole rooms are replaced (C3). Owns the board-level
 * paused / restored state (board §8): paused when the hub has been lost ≥ 10 s or a resync failed; restored only
 * after the post-reconnect snapshot was applied.
 */
@Injectable()
export class LiveBoardStore {
  private readonly api = inject(SpacePulseApi);
  private readonly hub = inject(LiveHub);
  private readonly announcer = inject(Announcer);

  readonly loadState = signal<BoardLoadState>('loading');
  /** A user-initiated load (initial / Try again) is in flight. */
  readonly loading = signal(true);
  /** Non-null after a failed load/resync caused by "Try again" (PageAlert `announceSeq`). */
  readonly errorAnnounceSeq = signal<number | null>(null);
  readonly resyncFailed = signal(false);
  readonly paused = signal(false);
  readonly banner = signal<BoardBanner>('none');
  /** Time of the latest applied message/snapshot as shown in the status line (refreshed ≤ every 5 s). */
  readonly dataAsOf = signal<Date | null>(null);

  private readonly displayed = signal<RoomMap>(new Map());
  readonly rooms = computed<RoomStatus[]>(() => sortedRooms(this.displayed()));

  private readonly clientNow = signal(Date.now());
  private readonly offsetMs = signal(0);
  /** Client clock + (R4 `generatedAtUtc` − client time at receipt) (§5.2). */
  readonly serverNowMs = computed(() => this.clientNow() + this.offsetMs());

  private authoritative: RoomMap = new Map();
  private buffer: RoomStatus[] = [];
  private syncing = true;
  private latestAppliedAt: Date | null = null;
  private announceCounter = 0;
  private readonly lastShown = new Map<string, number>();
  private readonly pendingShow = new Map<string, ReturnType<typeof setTimeout>>();
  private restoredTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly loads$ = new Subject<BoardLoadMode>();

  constructor() {
    const destroyRef = inject(DestroyRef);
    const tick = setInterval(() => this.onTick(), BOARD_TICK_MS);
    destroyRef.onDestroy(() => {
      clearInterval(tick);
      clearTimeout(this.restoredTimer);
      this.clearPending();
    });

    this.loads$
      .pipe(
        switchMap((mode) => this.fetch().pipe(map((outcome) => ({ mode, outcome })))),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe(({ mode, outcome }) => this.apply(mode, outcome));
    this.hub.roomStatus$.pipe(takeUntilDestroyed(destroyRef)).subscribe((room) => this.onPush(room));
    this.hub.connected$.pipe(takeUntilDestroyed(destroyRef)).subscribe(() => this.load('resync'));
    effect(() => {
      if (this.hub.paused()) untracked(() => this.enterPaused());
    });
    this.load('initial');
  }

  load(mode: BoardLoadMode): void {
    this.syncing = true;
    if (mode === 'initial' || mode === 'retry') this.loading.set(true);
    this.loads$.next(mode);
  }

  private fetch(): Observable<Outcome> {
    return this.api.getRoomStatus().pipe(
      map((snapshot): Outcome => ({ ok: true, snapshot })),
      catchError((err: unknown) => of<Outcome>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(mode: BoardLoadMode, outcome: Outcome): void {
    this.syncing = false;
    this.loading.set(false);
    if (outcome.ok) {
      this.applySnapshot(outcome.snapshot);
      return;
    }
    const buffered = this.buffer;
    this.buffer = [];
    if (outcome.error.kind === 'unauthorized') return; // shell 401 flow
    if (this.loadState() !== 'ready') {
      this.loadState.set('error');
      this.errorAnnounceSeq.set(mode === 'retry' ? ++this.announceCounter : null);
      return;
    }
    // Resync failed (board §8): keep the data, apply what arrived meanwhile, stay / become paused.
    for (const room of buffered) this.applyPush(room);
    this.resyncFailed.set(true);
    this.errorAnnounceSeq.set(mode === 'resync-retry' ? ++this.announceCounter : null);
    this.enterPaused();
  }

  private applySnapshot(snapshot: RoomStatusSnapshot): void {
    const generated = Date.parse(snapshot?.generatedAtUtc ?? '');
    const clientNow = Date.now();
    if (!Number.isNaN(generated)) this.offsetMs.set(generated - clientNow);
    this.clientNow.set(clientNow);
    const items: readonly unknown[] = Array.isArray(snapshot?.rooms) ? snapshot.rooms : [];
    this.authoritative = applySnapshot(this.authoritative, items, this.buffer);
    this.buffer = [];
    this.clearPending();
    this.displayed.set(this.authoritative);
    this.latestAppliedAt = new Date(this.serverNowMs());
    this.dataAsOf.set(this.latestAppliedAt);
    this.loadState.set('ready');
    this.resyncFailed.set(false);
    this.errorAnnounceSeq.set(null);
    if (this.paused() && this.hub.state() === 'connected') this.restore();
  }

  private onPush(room: RoomStatus): void {
    if (this.syncing || this.loadState() !== 'ready') {
      this.buffer.push(room);
      if (this.buffer.length > MAX_BUFFER) this.buffer.shift();
      return;
    }
    this.applyPush(room);
  }

  private applyPush(room: RoomStatus): void {
    const next = applyRoom(this.authoritative, room);
    if (next === this.authoritative) return; // C2: sequence ≤ known
    this.authoritative = next;
    this.latestAppliedAt = new Date(this.serverNowMs());
    this.show(room.roomId);
  }

  /** Throttle (≤ 1 visual update per tile per second, latest wins, never delayed by more than 1 s). */
  private show(roomId: string): void {
    if (this.pendingShow.has(roomId)) return;
    const wait = (this.lastShown.get(roomId) ?? Number.NEGATIVE_INFINITY) + TILE_THROTTLE_MS - Date.now();
    if (wait <= 0) {
      this.flushRoom(roomId);
      return;
    }
    this.pendingShow.set(
      roomId,
      setTimeout(() => {
        this.pendingShow.delete(roomId);
        this.flushRoom(roomId);
      }, wait),
    );
  }

  private flushRoom(roomId: string): void {
    this.lastShown.set(roomId, Date.now());
    const room = this.authoritative.get(roomId);
    this.displayed.update((current) => {
      const next = new Map(current);
      if (room) next.set(roomId, room);
      else next.delete(roomId);
      return next;
    });
  }

  private clearPending(): void {
    for (const timer of this.pendingShow.values()) clearTimeout(timer);
    this.pendingShow.clear();
  }

  private onTick(): void {
    this.clientNow.set(Date.now());
    if (!this.paused() && this.latestAppliedAt) this.dataAsOf.set(this.latestAppliedAt);
  }

  private enterPaused(): void {
    if (this.paused()) return;
    clearTimeout(this.restoredTimer);
    this.paused.set(true);
    this.banner.set('paused');
    this.announcer.announce('Live updates paused.');
  }

  private restore(): void {
    this.paused.set(false);
    this.banner.set('restored');
    this.announcer.announce('Live updates restored.');
    clearTimeout(this.restoredTimer);
    this.restoredTimer = setTimeout(() => {
      if (this.banner() === 'restored') this.banner.set('none');
    }, RESTORED_HIDE_MS);
  }
}
