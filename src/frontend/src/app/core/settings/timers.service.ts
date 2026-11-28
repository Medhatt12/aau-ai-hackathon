import { computed, inject, Injectable, signal } from '@angular/core';
import { Timers } from '../../contracts/rest-spacepulse-api-v1';
import { setOrgTimeZone } from '../../shared/time/org-time';
import { SpacePulseApi } from '../spacepulse-api';

/** Used when S1 is unavailable (live-status-board v2 §11 "S1 timers fail": 30 s, no message). */
export const DEFAULT_STALE_THRESHOLD_SECONDS = 30;

/**
 * S1 `GET /settings/timers` — fetched once per session and cached (my-bookings v3 §10.3), refreshed from the hub
 * `SettingsChanged` message (reserved). Supplies the org time zone (replaces the Europe/Vienna constant,
 * feat-003-004 design §4.7/§10), the stale threshold for the board and the grace label. Failures are silent;
 * the next `ensureLoaded()` call retries.
 */
@Injectable({ providedIn: 'root' })
export class TimersService {
  private readonly api = inject(SpacePulseApi);
  private readonly state = signal<Timers | null>(null);
  private inFlight = false;

  readonly timers = this.state.asReadonly();
  readonly staleThresholdSeconds = computed(
    () => this.state()?.staleThresholdSeconds ?? DEFAULT_STALE_THRESHOLD_SECONDS,
  );

  ensureLoaded(): void {
    if (this.state() !== null || this.inFlight) return;
    this.inFlight = true;
    this.api.getTimers().subscribe({
      next: (timers) => {
        this.inFlight = false;
        this.apply(timers);
      },
      error: () => {
        this.inFlight = false;
      },
    });
  }

  /** Applies an S1 response or a `SettingsChanged` payload; malformed values are ignored. */
  apply(timers: unknown): void {
    if (!isTimers(timers)) return;
    this.state.set(timers);
    setOrgTimeZone(timers.timeZone);
  }
}

function isTimers(value: unknown): value is Timers {
  if (typeof value !== 'object' || value === null) return false;
  const t = value as Record<string, unknown>;
  const positive = (v: unknown): boolean => typeof v === 'number' && Number.isFinite(v) && v > 0;
  return (
    typeof t['timeZone'] === 'string' &&
    positive(t['checkInLeadSeconds']) &&
    positive(t['gracePeriodSeconds']) &&
    positive(t['staleThresholdSeconds']) &&
    Array.isArray(t['overrides'])
  );
}

/**
 * Grace label (my-bookings v3 §10.3, US-011-AC7): whole minutes → "{n} min", otherwise "{n} s";
 * " (demo setting)" when `overrides` lists `gracePeriodSeconds`. Demo: "1 min (demo setting)".
 */
export function graceLabel(timers: Timers): string {
  const seconds = timers.gracePeriodSeconds;
  const base = seconds % 60 === 0 ? `${seconds / 60} min` : `${seconds} s`;
  return timers.overrides.includes('gracePeriodSeconds') ? `${base} (demo setting)` : base;
}
