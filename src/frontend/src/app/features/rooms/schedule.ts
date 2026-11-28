import { Role, ScheduleItem } from '../../contracts/rest-spacepulse-api-v1';
import {
  currentSlotMinutes,
  formatOrgRange,
  LocalDate,
  localDateOf,
  localMinutesOf,
  localToUtc,
} from '../../shared/time/org-time';
import { BOOKABLE_FROM, BOOKABLE_TO } from './search';

/** Latest local time (minutes) at which today still has bookable time (§6.4 "today after 21:45"). */
const LAST_SLOT_START = BOOKABLE_TO - 15;

export type SegmentKind = 'available' | 'booked' | 'own';

export interface ScheduleSegment {
  readonly kind: SegmentKind;
  readonly key: string;
  /** Complete row sentence: "Available 07:00–10:00", "Booked 10:00–11:00", "Your booking 14:00–15:00". */
  readonly label: string;
  readonly prefix: string;
  readonly range: string;
  /** Second line: own → title; FM view of others → "Sprint review · Emma" (parts omitted when absent). */
  readonly details: string | null;
  readonly item: ScheduleItem | null;
}

export interface ScheduleView {
  readonly isToday: boolean;
  /** Today and the current slot is after 07:00 — "Earlier times today have passed." (UX-F2-06). */
  readonly earlierPassed: boolean;
  /** Today and later than 21:45 — "No bookable time left today." */
  readonly dayOver: boolean;
  readonly segments: readonly ScheduleSegment[];
  readonly hasOwn: boolean;
}

/** Statuses that occupy time on the schedule (§6.2); all others show as available. */
const ACTIVE = new Set(['Confirmed', 'CheckedIn']);

/** R3 window for a local day: 07:00–22:00 org time → UTC. */
export function scheduleWindow(date: LocalDate): { fromUtc: string; toUtc: string } {
  return {
    fromUtc: localToUtc(date, BOOKABLE_FROM).toISOString(),
    toUtc: localToUtc(date, BOOKABLE_TO).toISOString(),
  };
}

/**
 * Builds the chronological rows covering 07:00–22:00 (today: from the current slot). Ownership comes
 * from the server flag `isOwn` (contract ITER-01-A1), never from display-name matching.
 */
export function buildSchedule(items: readonly ScheduleItem[], date: LocalDate, now: Date): ScheduleView {
  const isToday = date === localDateOf(now);
  const dayStart = localToUtc(date, BOOKABLE_FROM).getTime();
  const dayEnd = localToUtc(date, BOOKABLE_TO).getTime();
  const nowMinutes = localMinutesOf(now);
  if (isToday && nowMinutes > LAST_SLOT_START) {
    return { isToday, earlierPassed: true, dayOver: true, segments: [], hasOwn: false };
  }
  const windowStart = isToday
    ? Math.max(dayStart, localToUtc(date, currentSlotMinutes(now)).getTime())
    : dayStart;

  const booked = items
    .filter((item) => ACTIVE.has(item.status))
    .map((item) => ({ item, start: Date.parse(item.startUtc), end: Date.parse(item.endUtc) }))
    .filter((b) => b.end > windowStart && b.start < dayEnd)
    .sort((a, b) => a.start - b.start);

  const segments: ScheduleSegment[] = [];
  let cursor = windowStart;
  const pushAvailable = (from: number, to: number): void => {
    if (to <= from) return;
    const range = formatOrgRange(new Date(from), new Date(to));
    segments.push({
      kind: 'available',
      key: `a-${from}`,
      label: `Available ${range}`,
      prefix: 'Available',
      range,
      details: null,
      item: null,
    });
  };

  for (const b of booked) {
    pushAvailable(cursor, Math.min(b.start, dayEnd));
    const shownStart = Math.max(b.start, dayStart);
    const shownEnd = Math.min(b.end, dayEnd);
    const range = formatOrgRange(new Date(shownStart), new Date(shownEnd));
    const own = b.item.isOwn;
    const prefix = own ? 'Your booking' : 'Booked';
    const details = own
      ? (b.item.title ?? null)
      : [b.item.title, b.item.bookerDisplayName].filter((p): p is string => !!p).join(' · ') || null;
    segments.push({
      kind: own ? 'own' : 'booked',
      key: b.item.bookingId ?? `b-${b.start}-${b.end}`,
      label: `${prefix} ${range}`,
      prefix,
      range,
      details,
      item: b.item,
    });
    cursor = Math.max(cursor, shownEnd);
  }
  pushAvailable(cursor, dayEnd);

  return {
    isToday,
    earlierPassed: windowStart > dayStart,
    dayOver: false,
    segments,
    hasOwn: segments.some((s) => s.kind === 'own'),
  };
}

/**
 * FacilityManager may cancel another user's booking from the schedule (US-006-AC3/AC4): Confirmed, id present,
 * not yet started. The server stays authoritative (403 / 409 handled in the dialog).
 */
export function canCancelOnBehalf(item: ScheduleItem, role: Role | undefined, now: Date): boolean {
  return (
    role === 'FacilityManager' &&
    !item.isOwn &&
    item.status === 'Confirmed' &&
    !!item.bookingId &&
    now.getTime() < Date.parse(item.startUtc)
  );
}
