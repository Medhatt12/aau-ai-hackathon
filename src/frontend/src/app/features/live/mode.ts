import { RoomEnergy } from '../../contracts/rest-spacepulse-api-v1';
import { formatDuration } from '../../shared/time/format';
import { formatOrgClock, formatOrgClockSeconds } from '../../shared/time/org-time';

// ---------------------------------------------------------------------------------------------------------------
// ModeValue derivation — eco-mode-and-sustainability-dashboard.md §2/§3/§5 (US-020, US-021), contract v1.2
// `RoomEnergy`. Shared by the live board tile and the dashboard "Mode now" cell (US-023-AC5: same strings).
// Only what the backend reports is shown: missing / unrecognised data ⇒ "Mode unknown", never a default mode.
// ---------------------------------------------------------------------------------------------------------------

export type ModeIconName = 'leaf' | 'thermometer' | 'circle-alert' | 'circle-help';

export interface ModeView {
  /** `none` = room without indicator (Atlas "—"); `unknown` = "Mode unknown"; `known` = backend mode + state. */
  readonly kind: 'none' | 'unknown' | 'known';
  /** Visible text, e.g. "Eco (confirmed)", "Comfort — Unconfirmed (device offline)", "Mode unknown", "—". */
  readonly text: string;
  readonly icon: ModeIconName | null;
  /** Pending / unknown / none ⇒ `text-text-muted`. */
  readonly muted: boolean;
  /** Unconfirmed ⇒ the alert icon is `text-warning` (only colour on the Mode row). */
  readonly warning: boolean;
  /** Indicator evidence class for the badge; `null` ⇒ no badge. */
  readonly evidence: string | null;
  /** "Reason: …" line (AC10) or `null` (no line). */
  readonly reason: string | null;
  /** Wire `state` value when recognised (test hook / styling), else `null`. */
  readonly state: string | null;
  /** Identity of the displayed mode/state, used to detect changes. */
  readonly key: string;
  /** Announcement phrase (without final period) for transitions into a final state; `null` for pending/unknown. */
  readonly finalPhrase: string | null;
}

export interface ModeContext {
  /** The room has an indicator/sensor device (Atlas: `false` ⇒ "—" when `energy` is null). */
  readonly hasDevice: boolean;
  /** Eco vacancy delay D (E2) for the VacantNoBookingSoon / VacantWaiting reason text; `null` ⇒ no such line. */
  readonly ecoVacantDelaySeconds: number | null;
  /** Fallback evidence class when the energy payload carries none (room's device/occupancy evidence). */
  readonly fallbackEvidence: string | null;
  /** Live updates paused ⇒ hide the reason line and append " (as of hh:mm:ss)" when `pausedAsOf` is known (§3.1). */
  readonly paused?: boolean;
  readonly pausedAsOf?: Date | null;
}

const NO_INDICATOR: ModeView = {
  kind: 'none',
  text: '—',
  icon: null,
  muted: true,
  warning: false,
  evidence: null,
  reason: null,
  state: null,
  key: 'none',
  finalPhrase: null,
};

const UNCONFIRMED_REASON_TEXT: Readonly<Record<string, string>> = {
  NoAcknowledgement: 'no acknowledgement',
  DeviceOffline: 'device offline',
  Rejected: 'rejected',
  Failed: 'failed',
  Expired: 'expired',
};

type KnownMode = 'Eco' | 'Comfort';

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function knownMode(value: unknown): KnownMode | null {
  return value === 'Eco' || value === 'Comfort' ? value : null;
}

/** Reason line (eco-mode spec §3.3, design §7.1). Unrecognised / missing inputs ⇒ no line. */
export function modeReasonText(energy: Pick<RoomEnergy, 'reason' | 'nextBookingStartUtc'>, delaySeconds: number | null): string | null {
  const delay = typeof delaySeconds === 'number' && delaySeconds > 0 ? formatDuration(delaySeconds) : null;
  switch (energy.reason) {
    case 'VacantNoBookingSoon':
      return delay ? `Reason: Vacant ≥ ${delay}, no booking soon` : null;
    case 'VacantWaiting':
      return delay ? `Reason: Vacant — Eco after ${delay} vacant` : null;
    case 'Occupied':
      return 'Reason: Occupied';
    case 'BookedNow':
      return 'Reason: Booked now';
    case 'BookingSoon': {
      const start = energy.nextBookingStartUtc;
      return start && !Number.isNaN(Date.parse(start)) ? `Reason: Booking at ${formatOrgClock(start)}` : null;
    }
    case 'SensorUnknown':
      return 'Reason: Sensor unknown (fail-safe)';
    default:
      return null;
  }
}

/** Derives the ModeValue for a room's `energy` (shape-checked; anything unexpected ⇒ "Mode unknown"). */
export function deriveMode(energy: unknown, ctx: ModeContext): ModeView {
  if (energy === null || energy === undefined) {
    return ctx.hasDevice ? unknownMode(ctx) : NO_INDICATOR;
  }
  if (!isObject(energy)) return unknownMode(ctx);
  const mode = knownMode(energy['mode']);
  const state = energy['state'];
  if (mode === null) return unknownMode(ctx);

  const evidence = typeof energy['evidenceClass'] === 'string' ? energy['evidenceClass'] : ctx.fallbackEvidence;
  const modeIcon: ModeIconName = mode === 'Eco' ? 'leaf' : 'thermometer';
  let text: string;
  let icon: ModeIconName = modeIcon;
  let muted = false;
  let warning = false;
  let finalPhrase: string | null = null;
  let reasonKey = '';

  switch (state) {
    case 'Pending':
      text = `${mode} (pending)`;
      muted = true;
      break;
    case 'Confirmed':
      text = `${mode} (confirmed)`;
      finalPhrase = `mode now ${mode}, confirmed`;
      break;
    case 'ConfirmedLate':
      text = `${mode} (confirmed late)`;
      finalPhrase = `mode now ${mode}, confirmed late`;
      break;
    case 'Unconfirmed': {
      const raw = energy['unconfirmedReason'];
      const why = typeof raw === 'string' ? UNCONFIRMED_REASON_TEXT[raw] : undefined;
      reasonKey = typeof raw === 'string' ? raw : '';
      text = why ? `${mode} — Unconfirmed (${why})` : `${mode} — Unconfirmed`;
      icon = 'circle-alert';
      warning = true;
      finalPhrase = why ? `mode now ${mode}, unconfirmed, ${why}` : `mode now ${mode}, unconfirmed`;
      break;
    }
    default:
      return unknownMode(ctx);
  }

  const paused = ctx.paused ? (ctx.pausedAsOf ?? null) : null;
  if (paused) text += ` (as of ${formatOrgClockSeconds(paused)})`;
  const reason = ctx.paused
    ? null
    : modeReasonText(
        {
          reason: typeof energy['reason'] === 'string' ? energy['reason'] : '',
          nextBookingStartUtc: typeof energy['nextBookingStartUtc'] === 'string' ? energy['nextBookingStartUtc'] : null,
        },
        ctx.ecoVacantDelaySeconds,
      );

  return {
    kind: 'known',
    text,
    icon,
    muted,
    warning,
    evidence,
    reason,
    state,
    key: `${mode}|${state}|${reasonKey}`,
    finalPhrase,
  };
}

function unknownMode(ctx: ModeContext): ModeView {
  const paused = ctx.paused ? (ctx.pausedAsOf ?? null) : null;
  return {
    kind: 'unknown',
    text: paused ? `Mode unknown (as of ${formatOrgClockSeconds(paused)})` : 'Mode unknown',
    icon: 'circle-help',
    muted: true,
    warning: false,
    evidence: null,
    reason: null,
    state: null,
    key: 'unknown',
    finalPhrase: null,
  };
}
