import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { IconName } from '../../shared/ui/icon';
import { addDays, formatOrgClock, formatOrgRange, localDateOf, localToUtc } from '../../shared/time/org-time';

const DAY_MS = 86_400_000;

/** B2 window (§4): now − 7 days … start of (today + 15 days) in the org zone. */
export function myBookingsWindow(now: Date): { fromUtc: string; toUtc: string } {
  return {
    fromUtc: new Date(now.getTime() - 7 * DAY_MS).toISOString(),
    toUtc: localToUtc(addDays(localDateOf(now), 15), 0).toISOString(),
  };
}

/**
 * End used for section membership: `effectiveEndUtc` if present, else `endUtc`. Exceptions: `Cancelled`,
 * `AutoReleased` and `ReleasedEarly` keep their slot end (their `effectiveEndUtc` is the cancel/release time), so
 * cards don't move after a cancel or a release (my-bookings v2.1 D-2, v3 D-3).
 */
function endOf(booking: Booking): number {
  if (booking.status === 'Cancelled' || booking.status === 'AutoReleased' || booking.status === 'ReleasedEarly') {
    return Date.parse(booking.endUtc);
  }
  return Date.parse(booking.effectiveEndUtc ?? booking.endUtc);
}

/**
 * Upcoming = end after now (any status); Past 7 days = the rest. Both ascending by start (API order kept
 * for equal starts — Array.prototype.sort is stable).
 */
export function splitSections(bookings: readonly Booking[], now: Date): { upcoming: Booking[]; past: Booking[] } {
  const sorted = [...bookings].sort((a, b) => Date.parse(a.startUtc) - Date.parse(b.startUtc));
  const t = now.getTime();
  return {
    upcoming: sorted.filter((b) => endOf(b) > t),
    past: sorted.filter((b) => endOf(b) <= t),
  };
}

/**
 * Display status derived like the server (booking design §6): `Confirmed`/`CheckedIn` with `endUtc ≤ now` is
 * reported as `Completed`. Keeps cards correct when a booking ends while the page stays open (CR-F2-04).
 */
export function displayStatus(booking: Booking, now: Date): string {
  if (
    (booking.status === 'Confirmed' || booking.status === 'CheckedIn') &&
    Date.parse(booking.endUtc) <= now.getTime()
  ) {
    return 'Completed';
  }
  return booking.status;
}

/** Cancel is offered only for `Confirmed` bookings that have not started (US-006-AC2/AC4). */
export function canCancel(booking: Booking, now: Date): boolean {
  return booking.status === 'Confirmed' && now.getTime() < Date.parse(booking.startUtc);
}

/**
 * A `Confirmed` booking that is running (`start ≤ now < end`): helper "Started — can no longer be cancelled."
 * and no button. Once it has ended it shows as `Completed` without the helper.
 */
export function hasStartedUncancellable(booking: Booking, now: Date): boolean {
  const t = now.getTime();
  return booking.status === 'Confirmed' && t >= Date.parse(booking.startUtc) && t < Date.parse(booking.endUtc);
}

export interface StatusView {
  readonly icon: IconName;
  readonly label: string;
}

/** Status labels (§5) — every contract value renders as text; unknown values → "Status unknown". */
export function statusView(status: string): StatusView {
  switch (status) {
    case 'Confirmed':
      return { icon: 'calendar-check', label: 'Confirmed' };
    case 'Cancelled':
      return { icon: 'calendar-x', label: 'Cancelled' };
    case 'Completed':
      return { icon: 'check', label: 'Completed' };
    case 'CheckedIn':
      return { icon: 'circle-check', label: 'Checked in' };
    case 'ReleasedEarly':
      return { icon: 'log-out', label: 'Released early' };
    case 'AutoReleased':
      return { icon: 'timer-off', label: 'Auto-released' };
    default:
      return { icon: 'circle-help', label: 'Status unknown' };
  }
}

export const UNCONFIRMED_FLAG = 'UnconfirmedSensorUnknown';
export const UNCONFIRMED_TEXT = 'Unconfirmed — sensor unknown';

export function isUnconfirmed(booking: Booking): boolean {
  return booking.flags.includes(UNCONFIRMED_FLAG);
}

// ---------------------------------------------------------------------------------------------------------------
// ITER-02 card states (my-bookings-check-in-release.md v3 §10.2). O = opensAt, G = graceExpiresAt, S = start,
// E = end; "now" = client clock — the server decides every action.
// ---------------------------------------------------------------------------------------------------------------

export type CardState = 'A' | 'B' | 'C' | 'D' | 'E' | 'F' | 'G' | 'H' | 'I';

interface CheckInSpan {
  readonly opens: number;
  readonly grace: number;
}

function windowOf(booking: Booking): CheckInSpan | null {
  const opens = Date.parse(booking.checkInWindow?.opensAtUtc ?? '');
  const grace = Date.parse(booking.checkInWindow?.graceExpiresAtUtc ?? '');
  return Number.isNaN(opens) || Number.isNaN(grace) ? null : { opens, grace };
}

export function cardState(booking: Booking, now: Date): CardState {
  const status = displayStatus(booking, now);
  const t = now.getTime();
  switch (status) {
    case 'Completed':
      return 'H';
    case 'AutoReleased':
      return 'G';
    case 'CheckedIn':
      return 'F';
    case 'Confirmed': {
      if (isUnconfirmed(booking)) return 'E';
      const window = windowOf(booking);
      if (!window) return 'A';
      if (t < window.opens) return 'A';
      if (t < window.grace) return t < Date.parse(booking.startUtc) ? 'B' : 'C';
      return 'D';
    }
    default:
      return 'I'; // Cancelled, ReleasedEarly, unrecognised
  }
}

/** Check in is offered in states B and C only (`O ≤ now < G`, Confirmed, no flag) — US-012, PO-DEC-ITER02-6. */
export function canCheckIn(booking: Booking, now: Date): boolean {
  const state = cardState(booking, now);
  return state === 'B' || state === 'C';
}

/** Status line: state E replaces "Confirmed" with the Unconfirmed label (§5 v3). */
export function cardStatusView(booking: Booking, now: Date): StatusView {
  if (cardState(booking, now) === 'E') return { icon: 'circle-help', label: UNCONFIRMED_TEXT };
  return statusView(displayStatus(booking, now));
}

export type CardLineKind =
  | 'checkin-helper'
  | 'checkin-closed'
  | 'unconfirmed-explanation'
  | 'checked-in-at'
  | 'released-at'
  | 'flag'
  | 'started-helper'
  | 'window';

export interface CardLine {
  readonly kind: CardLineKind;
  /** Segments joined by " · "; each segment never wraps internally (window line rule §10.3). */
  readonly segments: readonly string[];
}

const line = (kind: CardLineKind, ...segments: string[]): CardLine => ({ kind, segments });

/** CheckInWindowLine (§10.3): "Check-in window: {O}–{G} · Grace: {grace}"; grace omitted when S1 failed. */
function windowLine(booking: Booking, grace: string | null): CardLine | null {
  if (!windowOf(booking)) return null;
  const range = formatOrgRange(booking.checkInWindow.opensAtUtc, booking.checkInWindow.graceExpiresAtUtc);
  return grace ? line('window', `Check-in window: ${range}`, `Grace: ${grace}`) : line('window', `Check-in window: ${range}`);
}

/** Extra lines below the status line, in spec order (§10.2 table; §5 for state I). */
export function cardLines(booking: Booking, now: Date, roomName: string, grace: string | null): CardLine[] {
  const state = cardState(booking, now);
  const lines: (CardLine | null)[] = [];
  const graceTime = booking.checkInWindow ? formatOrgClock(booking.checkInWindow.graceExpiresAtUtc) : '';
  const started = now.getTime() >= Date.parse(booking.startUtc);
  switch (state) {
    case 'A':
      lines.push(windowLine(booking, grace));
      break;
    case 'B':
    case 'C':
      lines.push(line('checkin-helper', `Check in by ${graceTime}, or the room may be released for others.`));
      lines.push(windowLine(booking, grace));
      break;
    case 'D':
      lines.push(line('checkin-closed', `Check-in closed at ${graceTime} — checking whether the room is in use.`));
      lines.push(windowLine(booking, grace));
      if (started) lines.push(line('started-helper', 'Started — can no longer be cancelled.'));
      break;
    case 'E':
      lines.push(
        line(
          'unconfirmed-explanation',
          `We couldn't confirm whether ${roomName} is in use, so it wasn't released. ` +
            `Your booking stays active until ${formatOrgClock(booking.endUtc)}.`,
        ),
      );
      lines.push(windowLine(booking, grace));
      break;
    case 'F':
      if (booking.checkIn) {
        const at = formatOrgClock(booking.checkIn.atUtc);
        lines.push(
          line(
            'checked-in-at',
            booking.checkIn.method === 'Presence'
              ? `Checked in at ${at} — presence detected by the room sensor.`
              : `Checked in at ${at}.`,
          ),
        );
      }
      lines.push(windowLine(booking, grace));
      if (isUnconfirmed(booking)) lines.push(line('flag', UNCONFIRMED_TEXT)); // should not occur — never hide data
      break;
    case 'G':
      lines.push(line('released-at', `Released at ${formatOrgClock(booking.effectiveEndUtc)} — no one checked in.`));
      lines.push(windowLine(booking, grace));
      break;
    case 'H':
      if (isUnconfirmed(booking)) lines.push(line('flag', UNCONFIRMED_TEXT));
      break;
    case 'I':
      if (booking.status === 'ReleasedEarly') {
        lines.push(line('released-at', `Released at ${formatOrgClock(booking.effectiveEndUtc)}.`));
      }
      break;
  }
  return lines.filter((l): l is CardLine => l !== null);
}

/**
 * Future instants at which a card's state changes (O, G, S, E) — used for exact re-evaluation at the window
 * boundaries (§10.5 "Timers").
 */
export function stateBoundaries(booking: Booking): number[] {
  return [
    Date.parse(booking.checkInWindow?.opensAtUtc ?? ''),
    Date.parse(booking.checkInWindow?.graceExpiresAtUtc ?? ''),
    Date.parse(booking.startUtc),
    Date.parse(booking.endUtc),
  ].filter((t) => !Number.isNaN(t));
}
