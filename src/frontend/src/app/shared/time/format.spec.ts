import { formatConfigured, formatDuration, formatFixed2, formatLastSeen } from './format';

describe('formatDuration (eco-mode spec §3.4)', () => {
  it.each([
    [60, '1 min'],
    [600, '10 min'],
    [300, '5 min'],
    [90, '90 s'],
    [45, '45 s'],
  ])('%s s → %s', (seconds, expected) => {
    expect(formatDuration(seconds)).toBe(expected);
  });
});

describe('formatFixed2 (2 decimals, half away from zero, display only)', () => {
  it.each([
    [5, '5.00'],
    [5.0, '5.00'],
    [0, '0.00'],
    [2.5, '2.50'],
    [1.25, '1.25'],
    [0.125, '0.13'],
    [1.005, '1.01'],
    [2.345, '2.35'],
    [0.004999, '0.00'],
    [10.0000001, '10.00'],
    [-0.001, '0.00'], // never "-0.00"
    [-1.005, '-1.01'],
  ])('%s → %s', (value, expected) => {
    expect(formatFixed2(value)).toBe(expected);
  });

  it('missing or non-finite → null (rendered "Not available", never 0 / NaN)', () => {
    expect(formatFixed2(null)).toBeNull();
    expect(formatFixed2(undefined)).toBeNull();
    expect(formatFixed2(Number.NaN)).toBeNull();
    expect(formatFixed2(Number.POSITIVE_INFINITY)).toBeNull();
  });
});

describe('formatConfigured (max 3 decimals, no trailing zeros)', () => {
  it.each([
    [0.5, '0.5'],
    [0.2, '0.2'],
    [1, '1'],
    [1.0, '1'],
    [0.1234, '0.123'],
  ])('%s → %s', (value, expected) => {
    expect(formatConfigured(value)).toBe(expected);
  });

  it('missing → null', () => {
    expect(formatConfigured(null)).toBeNull();
    expect(formatConfigured(Number.NaN)).toBeNull();
  });
});

describe('formatLastSeen', () => {
  const now = new Date(2026, 10, 27, 14, 30, 0);
  const ago = (ms: number) => new Date(now.getTime() - ms).toISOString();

  it.each([
    [undefined, 'Never'],
    [ago(0), 'just now'],
    [ago(4_999), 'just now'],
    [ago(-30_000), 'just now'], // client clock behind server → clamp
    [ago(5_000), '5 s ago'],
    [ago(14_000), '10 s ago'],
    [ago(59_000), '55 s ago'],
    [ago(60_000), '1 min ago'],
    [ago(59 * 60_000), '59 min ago'],
  ])('%s → %s', (iso, expected) => {
    expect(formatLastSeen(iso, now)).toBe(expected);
  });

  it('same day ≥ 1 h → hh:mm; older → "26 Nov 14:02"', () => {
    expect(formatLastSeen(new Date(2026, 10, 27, 9, 5).toISOString(), now)).toBe('09:05');
    expect(formatLastSeen(new Date(2026, 10, 26, 14, 2).toISOString(), now)).toBe('26 Nov 14:02');
  });
});
