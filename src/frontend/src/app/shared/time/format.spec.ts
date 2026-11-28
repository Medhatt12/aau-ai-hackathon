import { formatLastSeen } from './format';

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
