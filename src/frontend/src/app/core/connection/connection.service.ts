import { HttpBackend, HttpClient } from '@angular/common/http';
import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { HealthPaths } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../a11y/announcer';

export type ConnectionBannerState = 'hidden' | 'offline' | 'unreachable' | 'restored';

/** Auto-retry schedule for the reachability ping: 5 s, 10 s, 30 s, then every 30 s (spec "Disconnected"). */
export const RETRY_DELAYS_MS: readonly number[] = [5_000, 10_000, 30_000];
export const RESTORED_HIDE_MS = 5_000;

/**
 * API reachability state for the ApiConnectionBanner.
 * Trigger: browser `offline`, or a request fails with network error / 502 / 503 / 504 **and**
 * the `GET /health/live` ping also fails.
 */
@Injectable({ providedIn: 'root' })
export class ConnectionService {
  // Bypasses interceptors so the ping can never trigger 401 handling or recursive failure reports.
  private readonly rawHttp = new HttpClient(inject(HttpBackend));
  private readonly announcer = inject(Announcer);

  private readonly stateSignal = signal<ConnectionBannerState>('hidden');
  private readonly lastDataAtSignal = signal<Date | null>(null);
  private readonly checkingSignal = signal(false);

  readonly state = this.stateSignal.asReadonly();
  /** Time of the last successful API response ("Data shown is from 14:02"). */
  readonly lastDataAt = this.lastDataAtSignal.asReadonly();
  readonly checking = this.checkingSignal.asReadonly();

  private retryIndex = 0;
  private retryTimer: ReturnType<typeof setTimeout> | undefined;
  private hideTimer: ReturnType<typeof setTimeout> | undefined;
  private pinging = false;

  constructor() {
    if (typeof window !== 'undefined') {
      const onOffline = () => this.markLost('offline');
      const onOnline = () => void this.ping();
      window.addEventListener('offline', onOffline);
      window.addEventListener('online', onOnline);
      inject(DestroyRef).onDestroy(() => {
        window.removeEventListener('offline', onOffline);
        window.removeEventListener('online', onOnline);
        this.clearTimers();
      });
    }
  }

  /** Any successful API response. */
  recordSuccess(at: Date = new Date()): void {
    this.lastDataAtSignal.set(at);
    this.markReachable();
  }

  /** The backend answered (e.g. with a 4xx) — reachable, but no new data. */
  recordReachable(): void {
    this.markReachable();
  }

  /** A request failed with a reachability-type error; confirm with a health ping. */
  reportFailure(): void {
    const state = this.stateSignal();
    if (state === 'offline' || state === 'unreachable' || this.pinging) return;
    void this.ping();
  }

  /** "Retry now" — pings immediately. */
  retryNow(): void {
    void this.ping();
  }

  async ping(): Promise<boolean> {
    this.pinging = true;
    this.checkingSignal.set(true);
    try {
      await firstValueFrom(this.rawHttp.get(HealthPaths.live, { responseType: 'text' }));
      this.markReachable();
      return true;
    } catch {
      this.markLost(
        typeof navigator !== 'undefined' && navigator.onLine === false ? 'offline' : 'unreachable',
      );
      return false;
    } finally {
      this.pinging = false;
      this.checkingSignal.set(false);
    }
  }

  private markLost(kind: 'offline' | 'unreachable'): void {
    const wasLost = this.isLost();
    clearTimeout(this.hideTimer);
    this.stateSignal.set(kind);
    if (!wasLost) this.retryIndex = 0;
    this.scheduleRetry();
  }

  private markReachable(): void {
    if (!this.isLost()) return;
    clearTimeout(this.retryTimer);
    this.retryIndex = 0;
    this.stateSignal.set('restored');
    this.announcer.announce('Connection restored.');
    clearTimeout(this.hideTimer);
    this.hideTimer = setTimeout(() => {
      if (this.stateSignal() === 'restored') this.stateSignal.set('hidden');
    }, RESTORED_HIDE_MS);
  }

  private scheduleRetry(): void {
    clearTimeout(this.retryTimer);
    const delay = RETRY_DELAYS_MS[Math.min(this.retryIndex, RETRY_DELAYS_MS.length - 1)];
    this.retryIndex++;
    this.retryTimer = setTimeout(() => void this.ping(), delay);
  }

  private isLost(): boolean {
    const state = this.stateSignal();
    return state === 'offline' || state === 'unreachable';
  }

  private clearTimers(): void {
    clearTimeout(this.retryTimer);
    clearTimeout(this.hideTimer);
  }
}
