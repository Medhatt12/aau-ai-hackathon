import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { IconName } from '../../shared/ui/icon';
import { addDays, localDateOf, localToUtc } from '../../shared/time/org-time';

const DAY_MS = 86_400_000;

/** B2 window (§4): now − 7 days … start of (today + 15 days) in the org zone. */
export function myBookingsWindow(now: Date): { fromUtc: string; toUtc: string } {
  return {
    fromUtc: new Date(now.getTime() - 7 * DAY_MS).toISOString(),
    toUtc: localToUtc(addDays(localDateOf(now), 15), 0).toISOString(),
  };
}

/**
 * End used for section membership: `effectiveEndUtc` if present, else `endUtc`. Exception: a `Cancelled`
 * booking keeps its slot end (its `effectiveEndUtc` is the cancel time), so a booking cancelled today for next
 * week stays under Upcoming and cards don't move after a cancel (my-bookings v2 §4).
 */
function endOf(booking: Booking): number {
  if (booking.status === 'Cancelled') return Date.parse(booking.endUtc);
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
