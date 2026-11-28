import { Room } from '../../contracts/rest-spacepulse-api-v1';
import {
  addDays,
  clockToMinutes,
  currentSlotMinutes,
  formatLocalDate,
  formatMinutesRange,
  LocalDate,
  localDateOf,
  localMinutesOf,
  localToUtc,
  minutesToClock,
  parseLocalDate,
} from '../../shared/time/org-time';

/** Booking rules mirrored on the client (BR-003/004/005; server stays authoritative). */
export const BOOKABLE_FROM = 7 * 60;
export const BOOKABLE_TO = 22 * 60;
export const SLOT_MINUTES = 15;
export const MIN_DURATION = 15;
export const MAX_DURATION = 4 * 60;
export const HORIZON_DAYS = 14;
/** Default start later than this moves the default search to the next day 09:00. */
const LATEST_DEFAULT_START = 21 * 60;
const NEXT_DAY_DEFAULT_START = 9 * 60;
const DEFAULT_DURATION = 60;

function steps(from: number, to: number): string[] {
  const list: string[] = [];
  for (let m = from; m <= to; m += SLOT_MINUTES) list.push(minutesToClock(m));
  return list;
}

/** Start options 07:00 … 21:45 (60), End options 07:15 … 22:00 (60) — always the full lists (§3). */
export const START_OPTIONS: readonly string[] = steps(BOOKABLE_FROM, BOOKABLE_TO - SLOT_MINUTES);
export const END_OPTIONS: readonly string[] = steps(BOOKABLE_FROM + SLOT_MINUTES, BOOKABLE_TO);

export type SearchField = 'date' | 'start' | 'end' | 'people';

/** People count accepted by the client (`min`/`max` on the input). */
export const PEOPLE_MIN = 1;
export const PEOPLE_MAX = 999;
export const SEARCH_FIELDS: readonly SearchField[] = ['date', 'start', 'end', 'people'];
export type FieldErrors = Partial<Record<SearchField, string>>;

/** Raw form values exactly as the native controls hold them. */
export interface SearchForm {
  readonly date: string;
  readonly start: string;
  readonly end: string;
  readonly people: string;
}

/** A validated, submitted search (the "last submitted search"). */
export interface SearchQuery {
  readonly date: LocalDate;
  readonly startMinutes: number;
  readonly endMinutes: number;
  readonly people: number;
  readonly startUtc: string;
  readonly endUtc: string;
}

/** Exact copy, room-discovery-and-booking.md v2 §4.3 (bold texts are FEAT-002/BR texts). */
export const VALIDATION = {
  dateMissing: 'Enter a date',
  dateInPast: 'Pick today or a later date',
  horizon: 'Bookings are possible up to 14 days ahead',
  hours: 'Bookable hours are 07:00–22:00',
  endBeforeStart: 'End time must be after start time',
  duration: 'Duration must be between 15 minutes and 4 hours',
  startPassed: (earliest: string): string => `Start time has passed. The earliest start today is ${earliest}.`,
  people: 'Enter the number of people (1 or more)',
} as const;

export const SEARCH_HINT = 'Vienna time. Bookings: 15 min to 4 h, 07:00–22:00, up to 14 days ahead.';

/** Search hint with the org zone's city ("Vienna time." unless S1 reports another zone, §4). */
export function searchHint(city: string): string {
  return `${city} time. Bookings: 15 min to 4 h, 07:00–22:00, up to 14 days ahead.`;
}

/** Defaults (§4.2): next 15-min boundary ≥ now, clamped to bookable hours; late evening → next day 09:00. */
export function defaultForm(now: Date): SearchForm {
  const today = localDateOf(now);
  const minutes = localMinutesOf(now);
  let start = Math.ceil(minutes / SLOT_MINUTES) * SLOT_MINUTES;
  let date = today;
  if (start < BOOKABLE_FROM) start = BOOKABLE_FROM;
  if (start > LATEST_DEFAULT_START) {
    start = NEXT_DAY_DEFAULT_START;
    date = addDays(today, 1);
  }
  const end = Math.min(start + DEFAULT_DURATION, BOOKABLE_TO);
  return { date, start: minutesToClock(start), end: minutesToClock(end), people: '1' };
}

/** A time value accepted from the URL: `HH:mm` on the 15-min grid (range is checked by validation). */
function parseGridTime(value: string | null | undefined): string | null {
  const minutes = clockToMinutes(value);
  return minutes !== null && minutes % SLOT_MINUTES === 0 ? minutesToClock(minutes) : null;
}

/**
 * Fills the form from `?date&start&end&people` (§2): unparsable values are ignored field-by-field
 * (default used); values that parse but violate a rule are kept so validation can show them.
 */
export function formFromParams(
  params: Readonly<Record<string, string | null | undefined>>,
  now: Date,
): { form: SearchForm; fromUrl: boolean } {
  const defaults = defaultForm(now);
  const date = parseLocalDate(params['date']) ? (params['date'] as string) : null;
  const start = parseGridTime(params['start']);
  const end = parseGridTime(params['end']);
  const peopleRaw = params['people'];
  const people = peopleRaw && /^\d{1,4}$/.test(peopleRaw) ? String(Number.parseInt(peopleRaw, 10)) : null;
  const form: SearchForm = {
    date: date ?? defaults.date,
    start: start ?? defaults.start,
    end: end ?? (start !== null ? endAfter(start, defaults) : defaults.end),
    people: people ?? defaults.people,
  };
  return { form, fromUrl: date !== null || start !== null || end !== null || people !== null };
}

function endAfter(start: string, defaults: SearchForm): string {
  const minutes = clockToMinutes(start) ?? clockToMinutes(defaults.start) ?? BOOKABLE_FROM;
  return minutesToClock(Math.min(minutes + DEFAULT_DURATION, BOOKABLE_TO));
}

/** When Start changes, End keeps the previous duration (clamped to 22:00). Changing End never changes Start. */
export function shiftEnd(previousStart: string, previousEnd: string, nextStart: string): string {
  const oldStart = clockToMinutes(previousStart);
  const oldEnd = clockToMinutes(previousEnd);
  const start = clockToMinutes(nextStart);
  if (start === null) return previousEnd;
  const duration = oldStart !== null && oldEnd !== null && oldEnd > oldStart ? oldEnd - oldStart : DEFAULT_DURATION;
  return minutesToClock(Math.min(start + duration, BOOKABLE_TO));
}

/** One message per field — first matching rule in the §4.3 order. */
export function validateSearch(form: SearchForm, now: Date): { errors: FieldErrors; query: SearchQuery | null } {
  const errors: FieldErrors = {};
  const today = localDateOf(now);

  const dateOk = parseLocalDate(form.date) !== null;
  if (!dateOk) errors.date = VALIDATION.dateMissing;
  else if (form.date < today) errors.date = VALIDATION.dateInPast;
  else if (form.date > addDays(today, HORIZON_DAYS)) errors.date = VALIDATION.horizon;

  const start = clockToMinutes(form.start);
  const end = clockToMinutes(form.end);
  if (start === null || start < BOOKABLE_FROM || start >= BOOKABLE_TO) errors.start = VALIDATION.hours;
  if (end === null || end <= BOOKABLE_FROM || end > BOOKABLE_TO) errors.end = VALIDATION.hours;

  if (start !== null && end !== null && !errors.end) {
    if (end <= start) errors.end = VALIDATION.endBeforeStart;
    else if (end - start < MIN_DURATION || end - start > MAX_DURATION) errors.end = VALIDATION.duration;
  }

  if (!errors.start && !errors.date && start !== null && form.date === today) {
    const earliest = currentSlotMinutes(now);
    if (start < earliest) errors.start = VALIDATION.startPassed(minutesToClock(earliest));
  }

  const people = /^\d+$/.test(form.people.trim()) ? Number.parseInt(form.people.trim(), 10) : NaN;
  // Client cap 1–999 (CR-F2-06): avoids int32 overflow → generic error; the server stays authoritative.
  if (!Number.isInteger(people) || people < PEOPLE_MIN || people > PEOPLE_MAX) errors.people = VALIDATION.people;

  if (Object.keys(errors).length > 0 || start === null || end === null) return { errors, query: null };
  return {
    errors,
    query: {
      date: form.date,
      startMinutes: start,
      endMinutes: end,
      people,
      startUtc: localToUtc(form.date, start).toISOString(),
      endUtc: localToUtc(form.date, end).toISOString(),
    },
  };
}

/**
 * Re-validation after the first failed submit (§4.3): the changed field gets its current error (or none);
 * other fields only lose or update errors they already show — new errors there wait for the next submit.
 */
export function revalidate(current: FieldErrors, changed: SearchField, form: SearchForm, now: Date): FieldErrors {
  const fresh = validateSearch(form, now).errors;
  const next: FieldErrors = {};
  for (const field of SEARCH_FIELDS) {
    if (field === changed || current[field] !== undefined) {
      const message = fresh[field];
      if (message !== undefined) next[field] = message;
    }
  }
  return next;
}

export function queryParamsOf(query: SearchQuery): Record<string, string> {
  return {
    date: query.date,
    start: minutesToClock(query.startMinutes),
    end: minutesToClock(query.endMinutes),
    people: query.people.toString(),
  };
}

// ---------- Results (§4.4–4.6) ----------

export interface SearchResults {
  /** R2 result, server order (sorted by name). */
  readonly available: readonly Room[];
  /** R1 rooms with capacity ≥ people that are not in R2, by name; null when R1 failed. */
  readonly unavailable: readonly Room[] | null;
  /** Number of R1 rooms with capacity < people; null when R1 failed. */
  readonly tooSmall: number | null;
  /** Largest capacity in R1; null when R1 failed or empty. */
  readonly largestCapacity: number | null;
  /** R1 is loaded and empty. */
  readonly emptyCatalog: boolean;
}

export function partitionResults(available: readonly Room[], catalog: readonly Room[] | null, people: number): SearchResults {
  if (catalog === null) {
    return { available, unavailable: null, tooSmall: null, largestCapacity: null, emptyCatalog: false };
  }
  const availableIds = new Set(available.map((r) => r.roomId));
  const unavailable = catalog
    .filter((r) => r.capacity >= people && !availableIds.has(r.roomId))
    .sort((a, b) => (a.name < b.name ? -1 : a.name > b.name ? 1 : 0));
  return {
    available,
    unavailable,
    tooSmall: catalog.filter((r) => r.capacity < people).length,
    largestCapacity: catalog.length > 0 ? Math.max(...catalog.map((r) => r.capacity)) : null,
    emptyCatalog: catalog.length === 0,
  };
}

const plural = (n: number, one: string, many: string): string => `${n} ${n === 1 ? one : many}`;

export function peopleText(people: number): string {
  return plural(people, 'person', 'people');
}

/** "Tue 1 Dec, 10:30–11:30" */
export function slotText(query: SearchQuery): string {
  return `${formatLocalDate(query.date)}, ${formatMinutesRange(query.startMinutes, query.endMinutes)}`;
}

/** "2 rooms available · Tue 1 Dec, 10:30–11:30 · 4 people" */
export function summaryText(count: number, query: SearchQuery): string {
  return `${plural(count, 'room', 'rooms')} available · ${slotText(query)} · ${peopleText(query.people)}`;
}

/** Announced once per user-initiated search (global polite announcer). */
export function announcementText(count: number, query: SearchQuery): string {
  return count === 0
    ? `No rooms available for ${slotText(query)}.`
    : `${plural(count, 'room', 'rooms')} available for ${slotText(query)}.`;
}

/** "1 room with fewer than 4 seats is not shown." / "3 rooms with fewer than 8 seats are not shown." */
export function tooSmallText(count: number, people: number): string {
  return count === 1
    ? `1 room with fewer than ${people} seats is not shown.`
    : `${count} rooms with fewer than ${people} seats are not shown.`;
}

export interface EmptyCopy {
  readonly title: string;
  readonly hint: string | null;
}

export function emptyCopy(results: SearchResults, query: SearchQuery): EmptyCopy {
  if (results.emptyCatalog) return { title: 'No rooms available yet.', hint: null };
  if (results.largestCapacity !== null && query.people > results.largestCapacity) {
    return {
      title: `No room has ${query.people} or more seats. The largest room has ${results.largestCapacity}.`,
      hint: 'Lower the number of people to see rooms.',
    };
  }
  return {
    title: `No rooms are available for ${slotText(query)} for ${peopleText(query.people)}.`,
    hint: 'Try another time or fewer people.',
  };
}

/** "display" → "Display", "video-conference" → "Video conference". */
export function equipmentLabel(value: string): string {
  const text = value.replace(/[-_]+/g, ' ').trim();
  return text.charAt(0).toUpperCase() + text.slice(1);
}

export function equipmentText(room: Room): string {
  return room.equipment.length === 0 ? 'No equipment listed' : room.equipment.map(equipmentLabel).join(' · ');
}
