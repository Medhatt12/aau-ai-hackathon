import { inject, Injectable, signal } from '@angular/core';
import { EcoTimers } from '../../contracts/rest-spacepulse-api-v1';
import { formatDuration } from '../../shared/time/format';
import { SpacePulseApi } from '../spacepulse-api';

/** `EcoTimers.overrides` names that make the timers a "demo setting" on the board footer (US-020-AC9). */
const DEMO_OVERRIDES: readonly string[] = ['ecoVacantDelaySeconds', 'ecoMinIntervalSeconds'];

/**
 * E2 `GET /settings/eco-timers` (rest-api-v1 v1.2) — fetched once per session and cached, like S1. Supplies the
 * Eco vacancy delay D for the board reason line and the demo-timer footer (eco-mode spec §3.3/§4). Failures are
 * silent (no footer, no D-dependent reason text); the next `ensureLoaded()` call retries.
 */
@Injectable({ providedIn: 'root' })
export class EcoTimersService {
  private readonly api = inject(SpacePulseApi);
  private readonly state = signal<EcoTimers | null>(null);
  private inFlight = false;

  readonly timers = this.state.asReadonly();

  ensureLoaded(): void {
    if (this.state() !== null || this.inFlight) return;
    this.inFlight = true;
    this.api.getEcoTimers().subscribe({
      next: (timers) => {
        this.inFlight = false;
        this.apply(timers);
      },
      error: () => {
        this.inFlight = false;
      },
    });
  }

  /** Applies an E2 response (or the copy embedded in E1); malformed values are ignored. */
  apply(timers: unknown): void {
    if (isEcoTimers(timers)) this.state.set(timers);
  }
}

export function isEcoTimers(value: unknown): value is EcoTimers {
  if (typeof value !== 'object' || value === null) return false;
  const t = value as Record<string, unknown>;
  const positive = (v: unknown): boolean => typeof v === 'number' && Number.isFinite(v) && v > 0;
  return (
    positive(t['ecoVacantDelaySeconds']) &&
    positive(t['ecoMinIntervalSeconds']) &&
    positive(t['ecoLookaheadSeconds']) &&
    Array.isArray(t['overrides'])
  );
}

/** D or M differs from its default (per `overrides`). */
export function isEcoDemoSetting(timers: EcoTimers): boolean {
  return timers.overrides.some((name) => DEMO_OVERRIDES.includes(name));
}

/** "Eco after 1 min vacant · Eco re-switch ≥ 1 min" (eco-mode spec §4 / §11). */
export function ecoTimersText(timers: EcoTimers): string {
  return `Eco after ${formatDuration(timers.ecoVacantDelaySeconds)} vacant · Eco re-switch ≥ ${formatDuration(timers.ecoMinIntervalSeconds)}`;
}

/** Board footer (US-020-AC9): only when D or M is a demo override; otherwise `null` (no footer). */
export function ecoDemoFooter(timers: EcoTimers | null): string | null {
  return timers && isEcoDemoSetting(timers) ? `${ecoTimersText(timers)} (demo setting)` : null;
}

/** Dashboard assumption line: "Eco timers: … (demo setting)" or, at defaults, without the suffix. */
export function ecoTimersAssumption(timers: EcoTimers): string {
  return `Eco timers: ${ecoTimersText(timers)}${isEcoDemoSetting(timers) ? ' (demo setting)' : ''}`;
}
