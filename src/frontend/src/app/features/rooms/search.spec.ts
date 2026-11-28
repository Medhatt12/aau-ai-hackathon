import { Room } from '../../contracts/rest-spacepulse-api-v1';
import { room, SEED_ROOMS } from '../../testing/booking-fixtures';
import {
  announcementText,
  defaultForm,
  emptyCopy,
  END_OPTIONS,
  equipmentText,
  formFromParams,
  partitionResults,
  queryParamsOf,
  revalidate,
  SearchForm,
  shiftEnd,
  START_OPTIONS,
  summaryText,
  tooSmallText,
  validateSearch,
  VALIDATION,
} from './search';

/** Vienna wall clock on Mon 30 Nov 2026 (CET = UTC+1). */
const at = (hhmm: string, date = '2026-11-30'): Date => {
  const [h, m] = hhmm.split(':').map(Number);
  return new Date(Date.UTC(Number(date.slice(0, 4)), Number(date.slice(5, 7)) - 1, Number(date.slice(8, 10)), h - 1, m));
};
const NOW = at('09:02');
const form = (partial: Partial<SearchForm> = {}): SearchForm => ({
  date: '2026-12-01',
  start: '10:30',
  end: '11:30',
  people: '4',
  ...partial,
});
const rooms = (...ids: string[]): Room[] => SEED_ROOMS.filter((r) => ids.includes(r.roomId));

describe('search — slot model and defaults (§3, §4.2)', () => {
  it('UX-BK-02: Start 07:00…21:45 and End 07:15…22:00 in 15-min steps (60 each)', () => {
    expect(START_OPTIONS.length).toBe(60);
    expect(END_OPTIONS.length).toBe(60);
    expect([START_OPTIONS[0], START_OPTIONS[1], START_OPTIONS.at(-1)]).toEqual(['07:00', '07:15', '21:45']);
    expect([END_OPTIONS[0], END_OPTIONS.at(-1)]).toEqual(['07:15', '22:00']);
    expect(START_OPTIONS.every((t) => Number(t.slice(3)) % 15 === 0)).toBe(true);
  });

  it('defaults to the next 15-min boundary, +1 h, 1 person', () => {
    expect(defaultForm(at('13:20'))).toEqual({ date: '2026-11-30', start: '13:30', end: '14:30', people: '1' });
    expect(defaultForm(at('13:15')).start).toBe('13:15');
    expect(defaultForm(at('06:10'))).toMatchObject({ date: '2026-11-30', start: '07:00', end: '08:00' });
    expect(defaultForm(at('21:00'))).toMatchObject({ date: '2026-11-30', start: '21:00', end: '22:00' });
    expect(defaultForm(at('21:10'))).toMatchObject({ date: '2026-12-01', start: '09:00', end: '10:00' });
    expect(defaultForm(at('20:50'))).toMatchObject({ start: '21:00', end: '22:00' });
  });

  it('UX-BK-02: changing Start keeps the duration (clamped to 22:00)', () => {
    expect(shiftEnd('10:30', '11:30', '13:00')).toBe('14:00');
    expect(shiftEnd('10:00', '12:00', '21:00')).toBe('22:00');
    expect(shiftEnd('12:00', '11:00', '09:00')).toBe('10:00'); // invalid previous range → 1 h
  });
});

describe('search — validation (§4.3, US-003-AC3, US-004-AC2/AC3/AC4/AC9)', () => {
  it('accepts a valid search and converts to UTC', () => {
    const { errors, query } = validateSearch(form(), NOW);
    expect(errors).toEqual({});
    expect(query).toEqual({
      date: '2026-12-01',
      startMinutes: 630,
      endMinutes: 690,
      people: 4,
      startUtc: '2026-12-01T09:30:00.000Z',
      endUtc: '2026-12-01T10:30:00.000Z',
    });
  });

  it.each<[string, Partial<SearchForm>, Partial<Record<keyof SearchForm, string>>]>([
    ['date empty', { date: '' }, { date: VALIDATION.dateMissing }],
    ['date before today', { date: '2026-11-29' }, { date: 'Pick today or a later date' }],
    ['date > today + 14 (T+15)', { date: '2026-12-15' }, { date: 'Bookings are possible up to 14 days ahead' }],
    ['start outside bookable hours', { start: '06:45', end: '07:30' }, { start: 'Bookable hours are 07:00–22:00' }],
    ['end outside bookable hours', { start: '21:30', end: '22:30' }, { end: 'Bookable hours are 07:00–22:00' }],
    ['end ≤ start', { start: '11:30', end: '11:30' }, { end: 'End time must be after start time' }],
    ['duration > 4 h', { start: '10:00', end: '14:15' }, { end: 'Duration must be between 15 minutes and 4 hours' }],
    ['people empty', { people: '' }, { people: 'Enter the number of people (1 or more)' }],
    ['people 0', { people: '0' }, { people: 'Enter the number of people (1 or more)' }],
    ['people not an integer', { people: '2.5' }, { people: 'Enter the number of people (1 or more)' }],
  ])('%s → exact message on the right field', (_name, patch, expected) => {
    const { errors, query } = validateSearch(form(patch), NOW);
    expect(query).toBeNull();
    expect(errors).toEqual(expected);
  });

  it('T+14 is accepted; 21:00–22:00 is accepted (US-004-AC4/AC9 boundaries)', () => {
    expect(validateSearch(form({ date: '2026-12-14' }), NOW).query).not.toBeNull();
    expect(validateSearch(form({ start: '21:00', end: '22:00' }), NOW).query).not.toBeNull();
  });

  it('rule 7: start before the current slot today (now 13:20 → 13:00 rejected, 13:15 accepted)', () => {
    const now = at('13:20');
    const rejected = validateSearch(form({ date: '2026-11-30', start: '13:00', end: '14:00' }), now);
    expect(rejected.errors).toEqual({ start: 'Start time has passed. The earliest start today is 13:15.' });
    expect(validateSearch(form({ date: '2026-11-30', start: '13:15', end: '14:00' }), now).query).not.toBeNull();
  });

  it('one message per field, several fields at once', () => {
    const { errors } = validateSearch(form({ date: '', start: '11:00', end: '10:00', people: '' }), NOW);
    expect(errors).toEqual({
      date: VALIDATION.dateMissing,
      end: VALIDATION.endBeforeStart,
      people: VALIDATION.people,
    });
  });

  it('re-validation: fixed errors disappear, untouched fields get no new errors', () => {
    const current = { end: VALIDATION.endBeforeStart };
    // Fixing End clears its error; the (now invalid) People field is not flagged until the next submit.
    expect(revalidate(current, 'end', form({ end: '12:00', people: '' }), NOW)).toEqual({});
    // The changed field may show its new error.
    expect(revalidate({}, 'people', form({ people: '0' }), NOW)).toEqual({ people: VALIDATION.people });
  });

  it('CR-F2-06: people is capped at 1–999 on the client', () => {
    expect(validateSearch(form({ people: '999' }), NOW).errors.people).toBeUndefined();
    expect(validateSearch(form({ people: '999' }), NOW).query?.people).toBe(999);
    for (const value of ['1000', '2147483648', '0']) {
      const { errors, query } = validateSearch(form({ people: value }), NOW);
      expect(errors.people).toBe(VALIDATION.people);
      expect(query).toBeNull();
    }
  });
});

describe('search — URL parameters (§2)', () => {
  it('fills valid values, ignores unparsable ones field-by-field, keeps rule-violating ones', () => {
    expect(formFromParams({ date: '2026-12-01', start: '10:30', end: '11:30', people: '4' }, NOW)).toEqual({
      form: form(),
      fromUrl: true,
    });
    const partial = formFromParams({ date: 'tomorrow', start: '10:10', end: '11:30', people: 'x' }, NOW);
    expect(partial.form).toEqual({ date: '2026-11-30', start: '09:15', end: '11:30', people: '1' });
    const violating = formFromParams({ date: '2026-12-01', start: '11:30', end: '10:30', people: '0' }, NOW);
    expect(violating.form).toMatchObject({ start: '11:30', end: '10:30', people: '0' });
    expect(formFromParams({}, NOW).fromUrl).toBe(false);
  });

  it('writes the submitted query back as HH:mm values', () => {
    const query = validateSearch(form(), NOW).query!;
    expect(queryParamsOf(query)).toEqual({ date: '2026-12-01', start: '10:30', end: '11:30', people: '4' });
  });
});

describe('search — results and copy (§4.4–§4.6, §9)', () => {
  const query4 = validateSearch(form(), NOW).query!;
  const query8 = validateSearch(form({ people: '8' }), NOW).query!;

  it('UX-BK-04 (US-003-AC1): Vega + Lyra available, Orion under "Not available", small rooms counted', () => {
    const r = partitionResults([room('lyra'), room('vega')], SEED_ROOMS, 4);
    expect(r.available.map((x) => x.name)).toEqual(['Lyra', 'Vega']); // server order (by name) kept
    expect(r.unavailable?.map((x) => x.name)).toEqual(['Atlas', 'Cygnus', 'Orion', 'Polaris']);
    expect(r.tooSmall).toBe(1);
    expect(tooSmallText(r.tooSmall!, 4)).toBe('1 room with fewer than 4 seats is not shown.');
    expect(summaryText(2, query4)).toBe('2 rooms available · Tue 1 Dec, 10:30–11:30 · 4 people');
    expect(announcementText(2, query4)).toBe('2 rooms available for Tue 1 Dec, 10:30–11:30.');
  });

  it('UX-BK-04 (US-003-AC2): 8 people → too-small note in plural', () => {
    const r = partitionResults(rooms('lyra'), SEED_ROOMS, 8);
    expect(r.tooSmall).toBe(4); // Orion 6, Vega 4, Nova 2, Atlas 4
    expect(tooSmallText(4, 8)).toBe('4 rooms with fewer than 8 seats are not shown.');
    expect(summaryText(1, query8)).toBe('1 room available · Tue 1 Dec, 10:30–11:30 · 8 people');
    const one = validateSearch(form({ people: '1' }), NOW).query!;
    expect(summaryText(1, one)).toBe('1 room available · Tue 1 Dec, 10:30–11:30 · 1 person');
  });

  it('R1 failure: only available rooms, other parts omitted', () => {
    const r = partitionResults(rooms('vega'), null, 4);
    expect(r).toEqual({ available: rooms('vega'), unavailable: null, tooSmall: null, largestCapacity: null, emptyCatalog: false });
  });

  it('empty-state copy variants', () => {
    expect(emptyCopy(partitionResults([], SEED_ROOMS, 4), query4)).toEqual({
      title: 'No rooms are available for Tue 1 Dec, 10:30–11:30 for 4 people.',
      hint: 'Try another time or fewer people.',
    });
    const q13 = validateSearch(form({ people: '13' }), NOW).query!;
    expect(emptyCopy(partitionResults([], SEED_ROOMS, 13), q13)).toEqual({
      title: 'No room has 13 or more seats. The largest room has 12.',
      hint: 'Lower the number of people to see rooms.',
    });
    expect(emptyCopy(partitionResults([], [], 4), query4).title).toBe('No rooms available yet.');
    expect(emptyCopy(partitionResults([], null, 13), q13).title).toBe(
      'No rooms are available for Tue 1 Dec, 10:30–11:30 for 13 people.',
    );
    expect(announcementText(0, query4)).toBe('No rooms available for Tue 1 Dec, 10:30–11:30.');
  });

  it('equipment text', () => {
    expect(equipmentText(SEED_ROOMS[2])).toBe('Display · Video conference');
    expect(equipmentText(SEED_ROOMS[1])).toBe('No equipment listed');
  });
});
