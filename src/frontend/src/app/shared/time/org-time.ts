import { signal } from '@angular/core';

/**
 * Organization time zone helpers (room-discovery-and-booking.md v2.2 §3, feat-002-booking-design §3).
 * All times are shown and entered in the organization zone — never the browser zone. Conversion uses the
 * IANA zone via `Intl` (DST-safe), never a fixed offset. The zone is `Timers.timeZone` from S1 once loaded
 * (feat-003-004 design §4.7/§10), else Europe/Vienna. It is held in a signal, so `computed`s that format
 * times re-evaluate when S1 changes the zone.
 */
export const ORG_TIME_ZONE = 'Europe/Vienna';

/** City name used in the "Vienna time." hint (default zone). */
export const ORG_CITY = 'Vienna';

const zoneState = signal(ORG_TIME_ZONE);

/** Current organization zone (reactive). */
export function orgTimeZone(): string {
  return zoneState();
}

/** Sets the organization zone from S1. Invalid or empty IANA names are ignored (keeps the current zone). */
export function setOrgTimeZone(timeZone: string | null | undefined): boolean {
  if (!timeZone) return false;
  try {
    new Intl.DateTimeFormat('en-US', { timeZone }).format(0);
  } catch {
    return false;
  }
  zoneState.set(timeZone);
  return true;
}

/** "Vienna" for `Europe/Vienna`, "New York" for `America/New_York` (search hint, room-discovery §4). */
export function orgCity(timeZone: string = orgTimeZone()): string {
  const last = timeZone.split('/').pop() ?? timeZone;
  return last.replace(/_/g, ' ');
}

const DAY_MS = 86_400_000;
const WEEKDAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** A calendar date in the organization zone, `YYYY-MM-DD`. */
export type LocalDate = string;

export interface ZonedParts {
  readonly year: number;
  readonly month: number;
  readonly day: number;
  readonly hour: number;
  readonly minute: number;
  readonly second: number;
}

const formatters = new Map<string, Intl.DateTimeFormat>();

function formatterFor(timeZone: string): Intl.DateTimeFormat {
  let formatter = formatters.get(timeZone);
  if (!formatter) {
    formatter = new Intl.DateTimeFormat('en-US', {
      timeZone,
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hourCycle: 'h23',
    });
    formatters.set(timeZone, formatter);
  }
  return formatter;
}

const pad = (n: number): string => n.toString().padStart(2, '0');

/** Wall-clock parts of an instant in the given zone. */
export function zonedParts(instant: Date, timeZone: string = orgTimeZone()): ZonedParts {
  const values: Record<string, number> = {};
  for (const part of formatterFor(timeZone).formatToParts(instant)) {
    if (part.type !== 'literal') values[part.type] = Number.parseInt(part.value, 10);
  }
  return {
    year: values['year'] ?? 0,
    month: values['month'] ?? 0,
    day: values['day'] ?? 0,
    hour: (values['hour'] ?? 0) % 24,
    minute: values['minute'] ?? 0,
    second: values['second'] ?? 0,
  };
}

/** Offset (ms) of the zone at the given instant: local wall clock − UTC. */
function offsetMs(instant: number, timeZone: string): number {
  const whole = Math.floor(instant / 1000) * 1000;
  const p = zonedParts(new Date(whole), timeZone);
  return Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute, p.second) - whole;
}

/** Parses `YYYY-MM-DD` (valid calendar date only). */
export function parseLocalDate(value: string | null | undefined): { y: number; m: number; d: number } | null {
  if (!value || !/^\d{4}-\d{2}-\d{2}$/.test(value)) return null;
  const [y, m, d] = value.split('-').map((v) => Number.parseInt(v, 10));
  const probe = new Date(Date.UTC(y, m - 1, d));
  if (probe.getUTCFullYear() !== y || probe.getUTCMonth() !== m - 1 || probe.getUTCDate() !== d) return null;
  return { y, m, d };
}

/** UTC instant of a local wall-clock time (`minutes` after local midnight) on a local date. */
export function localToUtc(date: LocalDate, minutes: number, timeZone: string = orgTimeZone()): Date {
  const parsed = parseLocalDate(date);
  if (!parsed) throw new Error(`Invalid local date: ${date}`);
  const guess = Date.UTC(parsed.y, parsed.m - 1, parsed.d, 0, minutes);
  const first = offsetMs(guess, timeZone);
  let result = guess - first;
  const second = offsetMs(result, timeZone);
  if (second !== first) result = guess - second;
  return new Date(result);
}

/** Local calendar date of an instant, `YYYY-MM-DD`. */
export function localDateOf(instant: Date, timeZone: string = orgTimeZone()): LocalDate {
  const p = zonedParts(instant, timeZone);
  return `${p.year}-${pad(p.month)}-${pad(p.day)}`;
}

/** Minutes after local midnight of an instant. */
export function localMinutesOf(instant: Date, timeZone: string = orgTimeZone()): number {
  const p = zonedParts(instant, timeZone);
  return p.hour * 60 + p.minute;
}

/** Calendar arithmetic on local dates (time-zone independent). */
export function addDays(date: LocalDate, days: number): LocalDate {
  const parsed = parseLocalDate(date);
  if (!parsed) throw new Error(`Invalid local date: ${date}`);
  const t = new Date(Date.UTC(parsed.y, parsed.m - 1, parsed.d) + days * DAY_MS);
  return `${t.getUTCFullYear()}-${pad(t.getUTCMonth() + 1)}-${pad(t.getUTCDate())}`;
}

/** `540` → `"09:00"`. */
export function minutesToClock(minutes: number): string {
  return `${pad(Math.floor(minutes / 60))}:${pad(minutes % 60)}`;
}

/** `"09:15"` → `555`; accepts 00:00–24:00. Returns null for anything else. */
export function clockToMinutes(value: string | null | undefined): number | null {
  if (!value) return null;
  const match = /^(\d{2}):(\d{2})$/.exec(value);
  if (!match) return null;
  const h = Number.parseInt(match[1], 10);
  const m = Number.parseInt(match[2], 10);
  if (m > 59 || h > 24 || (h === 24 && m !== 0)) return null;
  return h * 60 + m;
}

/** "Tue 1 Dec" for a local date (year never shown — horizon ≤ 14 days). */
export function formatLocalDate(date: LocalDate): string {
  const parsed = parseLocalDate(date);
  if (!parsed) return date;
  const weekday = new Date(Date.UTC(parsed.y, parsed.m - 1, parsed.d)).getUTCDay();
  return `${WEEKDAYS[weekday]} ${parsed.d} ${MONTHS[parsed.m - 1]}`;
}

/** "Tue 1 Dec" for an instant, in the organization zone. */
export function formatOrgDate(instant: Date | string): string {
  return formatLocalDate(localDateOf(toDate(instant)));
}

/** 24 h "14:02" for an instant, in the organization zone (seconds dropped — floor). */
export function formatOrgClock(instant: Date | string): string {
  return minutesToClock(localMinutesOf(toDate(instant)));
}

/** 24 h "14:02:09" for an instant, in the organization zone (live board times). */
export function formatOrgClockSeconds(instant: Date | string): string {
  const p = zonedParts(toDate(instant));
  return `${pad(p.hour)}:${pad(p.minute)}:${pad(p.second)}`;
}

/** "10:30–11:30" (en dash, no spaces) for two instants, in the organization zone. */
export function formatOrgRange(start: Date | string, end: Date | string): string {
  return `${formatOrgClock(start)}–${formatOrgClock(end)}`;
}

/** "10:30–11:30" for two local minute values. */
export function formatMinutesRange(startMinutes: number, endMinutes: number): string {
  return `${minutesToClock(startMinutes)}–${minutesToClock(endMinutes)}`;
}

/** Start of the current 15-min slot (minutes after local midnight). */
export function currentSlotMinutes(now: Date): number {
  return Math.floor(localMinutesOf(now) / 15) * 15;
}

function toDate(value: Date | string): Date {
  return typeof value === 'string' ? new Date(value) : value;
}
