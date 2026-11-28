import {
  addDays,
  clockToMinutes,
  currentSlotMinutes,
  formatLocalDate,
  formatOrgClock,
  formatOrgClockSeconds,
  formatOrgDate,
  formatOrgRange,
  localDateOf,
  localMinutesOf,
  localToUtc,
  minutesToClock,
  ORG_TIME_ZONE,
  orgCity,
  orgTimeZone,
  parseLocalDate,
  setOrgTimeZone,
} from './org-time';

describe('org-time (Europe/Vienna, DST-safe)', () => {
  it('converts local wall-clock times to UTC in winter (CET, +01:00) and summer (CEST, +02:00)', () => {
    expect(localToUtc('2026-12-01', 10 * 60 + 30).toISOString()).toBe('2026-12-01T09:30:00.000Z');
    expect(localToUtc('2026-07-01', 10 * 60).toISOString()).toBe('2026-07-01T08:00:00.000Z');
    expect(localToUtc('2026-12-01', 22 * 60).toISOString()).toBe('2026-12-01T21:00:00.000Z');
  });

  it('handles DST change days (design §3: 2027-03-28 09:00 local = 07:00Z)', () => {
    expect(localToUtc('2027-03-28', 9 * 60).toISOString()).toBe('2027-03-28T07:00:00.000Z');
    expect(localToUtc('2027-03-28', 7 * 60).toISOString()).toBe('2027-03-28T05:00:00.000Z');
    expect(localToUtc('2026-10-25', 9 * 60).toISOString()).toBe('2026-10-25T08:00:00.000Z');
    // Midnight before the spring switch (still CET).
    expect(localToUtc('2027-03-28', 0).toISOString()).toBe('2027-03-27T23:00:00.000Z');
  });

  it('formats instants in the organization zone regardless of the browser zone (UX-BK-18)', () => {
    vi.stubEnv('TZ', 'America/New_York');
    try {
      expect(formatOrgClock('2026-12-01T09:30:00Z')).toBe('10:30');
      expect(formatOrgRange('2026-12-01T09:30:00Z', '2026-12-01T10:30:00Z')).toBe('10:30–11:30');
      expect(formatOrgDate('2026-12-01T23:30:00Z')).toBe('Wed 2 Dec');
      expect(localDateOf(new Date('2026-12-01T23:30:00Z'))).toBe('2026-12-02');
      expect(localMinutesOf(new Date('2026-07-01T05:15:00Z'))).toBe(7 * 60 + 15);
      expect(localToUtc('2026-12-01', 10 * 60 + 30).toISOString()).toBe('2026-12-01T09:30:00.000Z');
    } finally {
      vi.unstubAllEnvs();
    }
  });

  it('formats local dates as "Tue 1 Dec" and does calendar arithmetic', () => {
    expect(formatLocalDate('2026-12-01')).toBe('Tue 1 Dec');
    expect(addDays('2026-11-30', 1)).toBe('2026-12-01');
    expect(addDays('2026-12-25', 14)).toBe('2027-01-08');
    expect(addDays('2026-12-01', -1)).toBe('2026-11-30');
  });

  it('parses only valid dates and HH:mm values', () => {
    expect(parseLocalDate('2026-02-30')).toBeNull();
    expect(parseLocalDate('2026-12-1')).toBeNull();
    expect(parseLocalDate('2026-12-01')).toEqual({ y: 2026, m: 12, d: 1 });
    expect(clockToMinutes('09:15')).toBe(555);
    expect(clockToMinutes('24:00')).toBe(1440);
    expect(clockToMinutes('24:15')).toBeNull();
    expect(clockToMinutes('9:15')).toBeNull();
    expect(minutesToClock(1320)).toBe('22:00');
  });

  it('computes the current 15-min slot (13:20 → 13:15)', () => {
    expect(currentSlotMinutes(new Date('2026-12-01T12:20:00Z'))).toBe(13 * 60 + 15);
    expect(currentSlotMinutes(new Date('2026-12-01T12:15:00Z'))).toBe(13 * 60 + 15);
  });

  it('formats HH:mm:ss for the live board', () => {
    expect(formatOrgClockSeconds('2026-11-27T09:10:31.900Z')).toBe('10:10:31');
  });

  it('S1 timeZone replaces the default zone (design §10); invalid zones are ignored; city for the search hint', () => {
    try {
      expect(setOrgTimeZone('Not/AZone')).toBe(false);
      expect(orgTimeZone()).toBe(ORG_TIME_ZONE);
      expect(orgCity()).toBe('Vienna');
      expect(setOrgTimeZone('America/New_York')).toBe(true);
      expect(formatOrgClock('2026-12-01T15:30:00Z')).toBe('10:30');
      expect(localToUtc('2026-12-01', 10 * 60 + 30).toISOString()).toBe('2026-12-01T15:30:00.000Z');
      expect(orgCity()).toBe('New York');
    } finally {
      setOrgTimeZone(ORG_TIME_ZONE);
    }
  });
});
