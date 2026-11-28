import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { ApiError } from '../../core/http/api-error';
import { graceLabel } from '../../core/settings/timers.service';
import { booking } from '../../testing/booking-fixtures';
import { DEMO_TIMERS } from '../../testing/test-helpers';
import { checkInErrorView } from './check-in-errors';
import { canCheckIn, cardLines, cardState, cardStatusView, splitSections } from './my-bookings';

// Production-like window: Orion 10:00–11:00 Vienna (09:00–10:00Z), lead 10 min, grace 10 min.
const ORION: Booking = booking({
  bookingId: 'b-orion',
  roomId: 'orion',
  startUtc: '2026-11-28T09:00:00Z',
  endUtc: '2026-11-28T10:00:00Z',
  checkInWindow: { opensAtUtc: '2026-11-28T08:50:00Z', graceExpiresAtUtc: '2026-11-28T09:10:00Z' },
});
const at = (iso: string): Date => new Date(iso);
const texts = (b: Booking, now: Date, grace: string | null = '10 min'): string[] =>
  cardLines(b, now, 'Orion', grace).map((l) => l.segments.join(' · '));

describe('card states A–I (FT-02, my-bookings v3 §10.2)', () => {
  it('A: before the window — window line, cancel possible, no check-in', () => {
    const now = at('2026-11-28T08:49:59Z');
    expect(cardState(ORION, now)).toBe('A');
    expect(canCheckIn(ORION, now)).toBe(false);
    expect(texts(ORION, now)).toEqual(['Check-in window: 09:50–10:10 · Grace: 10 min']);
  });

  it('B/C: check-in offered exactly from opensAt until before graceExpiresAt (static helper, no countdown)', () => {
    expect(cardState(ORION, at('2026-11-28T08:50:00Z'))).toBe('B');
    expect(cardState(ORION, at('2026-11-28T08:59:59Z'))).toBe('B');
    expect(cardState(ORION, at('2026-11-28T09:00:00Z'))).toBe('C');
    expect(cardState(ORION, at('2026-11-28T09:09:59Z'))).toBe('C');
    expect(canCheckIn(ORION, at('2026-11-28T09:09:59Z'))).toBe(true);
    expect(texts(ORION, at('2026-11-28T09:05:00Z'))).toEqual([
      'Check in by 10:10, or the room may be released for others.',
      'Check-in window: 09:50–10:10 · Grace: 10 min',
    ]); // C: no "Started — can no longer be cancelled."
  });

  it('D: at grace expiry the offer ends (PO-DEC-ITER02-6) — "checking" text, never "released"/"free"', () => {
    const now = at('2026-11-28T09:10:00Z');
    expect(cardState(ORION, now)).toBe('D');
    expect(canCheckIn(ORION, now)).toBe(false);
    const lines = texts(ORION, now);
    expect(lines[0]).toBe('Check-in closed at 10:10 — checking whether the room is in use.');
    expect(lines.join(' ')).not.toMatch(/was released|is free/i);
  });

  it('E (US-011-AC3/AC9, V-16): flag → "Unconfirmed — sensor unknown" status, explanation, no check-in even inside the window', () => {
    const flagged = { ...ORION, flags: ['UnconfirmedSensorUnknown'], ghost: { classification: 'Unverified' as const, evaluatedAtUtc: '2026-11-28T09:10:05Z' } };
    const now = at('2026-11-28T09:05:00Z');
    expect(cardState(flagged, now)).toBe('E');
    expect(canCheckIn(flagged, now)).toBe(false);
    expect(cardStatusView(flagged, now)).toEqual({ icon: 'circle-help', label: 'Unconfirmed — sensor unknown' });
    expect(texts(flagged, now)).toEqual([
      "We couldn't confirm whether Orion is in use, so it wasn't released. Your booking stays active until 11:00.",
      'Check-in window: 09:50–10:10 · Grace: 10 min',
    ]);
    // After the end: Completed + flag line (US-006-AC1 regression, V-17).
    const ended = at('2026-11-28T10:00:00Z');
    expect(cardState(flagged, ended)).toBe('H');
    expect(cardStatusView(flagged, ended).label).toBe('Completed');
    expect(texts(flagged, ended)).toEqual(['Unconfirmed — sensor unknown']);
  });

  it('F (US-012-AC1/AC4): checked in — manual vs presence wording', () => {
    const manual = { ...ORION, status: 'CheckedIn' as const, checkIn: { atUtc: '2026-11-28T08:55:00Z', method: 'Manual' as const } };
    const presence = { ...manual, checkIn: { atUtc: '2026-11-28T09:04:00Z', method: 'Presence' as const } };
    const now = at('2026-11-28T09:20:00Z');
    expect(cardState(manual, now)).toBe('F');
    expect(cardStatusView(manual, now).label).toBe('Checked in');
    expect(texts(manual, now)[0]).toBe('Checked in at 09:55.');
    expect(texts(presence, now)[0]).toBe('Checked in at 10:04 — presence detected by the room sensor.');
  });

  it('G (US-011-AC1): auto-released — "Released at 10:11 — no one checked in." and stays under Upcoming (D-3)', () => {
    const released = { ...ORION, status: 'AutoReleased' as const, effectiveEndUtc: '2026-11-28T09:11:00Z' };
    const now = at('2026-11-28T09:20:00Z');
    expect(cardState(released, now)).toBe('G');
    expect(cardStatusView(released, now)).toEqual({ icon: 'timer-off', label: 'Auto-released' });
    expect(texts(released, now)).toEqual([
      'Released at 10:11 — no one checked in.',
      'Check-in window: 09:50–10:10 · Grace: 10 min',
    ]);
    expect(splitSections([released], now).upcoming).toHaveLength(1);
  });

  it('I: cancelled / released early', () => {
    const early = { ...ORION, status: 'ReleasedEarly' as const, effectiveEndUtc: '2026-11-28T09:32:00Z' };
    expect(cardState(early, at('2026-11-28T09:40:00Z'))).toBe('I');
    expect(texts(early, at('2026-11-28T09:40:00Z'))).toEqual(['Released at 10:32.']);
    expect(cardState({ ...ORION, status: 'Cancelled' }, at('2026-11-28T08:00:00Z'))).toBe('I');
  });

  it('CheckInWindowLine without S1 omits the grace part', () => {
    expect(texts(ORION, at('2026-11-28T08:00:00Z'), null)).toEqual(['Check-in window: 09:50–10:10']);
  });
});

describe('graceLabel (US-011-AC7, §10.3)', () => {
  it('"1 min (demo setting)" for the demo stack; minutes / seconds otherwise', () => {
    expect(graceLabel(DEMO_TIMERS)).toBe('1 min (demo setting)');
    expect(graceLabel({ ...DEMO_TIMERS, gracePeriodSeconds: 600, overrides: [] })).toBe('10 min');
    expect(graceLabel({ ...DEMO_TIMERS, gracePeriodSeconds: 90 })).toBe('90 s (demo setting)');
  });
});

describe('checkInErrorView (§10.4.1)', () => {
  const err = (status: number, code: string | null, detail: string | null, retry: number | null = null) =>
    new ApiError(
      status === 0 ? 'network' : status === 403 ? 'forbidden' : status === 429 ? 'rate-limited' : status >= 500 ? 'server' : 'client',
      status,
      code,
      detail,
      retry,
    );

  it('server detail verbatim for booking.* codes, with fallbacks and follow-up actions', () => {
    expect(checkInErrorView(err(409, 'booking.check-in-not-open', 'Check-in opens at 09:50'), ORION)).toMatchObject({
      message: 'Check-in opens at 09:50',
      reevaluate: true,
      refetch: false,
    });
    expect(checkInErrorView(err(409, 'booking.check-in-not-open', null), ORION)?.message).toBe('Check-in opens at 09:50.');
    expect(checkInErrorView(err(409, 'booking.check-in-closed', 'Check-in closed at 10:10'), ORION)).toMatchObject({
      message: 'Check-in closed at 10:10',
      refetch: true,
    });
    expect(checkInErrorView(err(409, 'booking.check-in-closed', null), ORION)?.message).toBe('Check-in closed at 10:10.');
    expect(checkInErrorView(err(409, 'booking.invalid-state', 'Booking was released'), ORION)).toMatchObject({
      message: 'Booking was released',
      refetch: true,
    });
    expect(checkInErrorView(err(409, 'booking.invalid-state', null), ORION)?.message).toBe(
      'This booking can no longer be checked in.',
    );
  });

  it('403 / 404 / network / 5xx / 429 / 401', () => {
    expect(checkInErrorView(err(403, 'auth.forbidden', 'Forbidden'), ORION)).toMatchObject({
      message: 'You can only check in to your own bookings.',
      refetch: true,
    });
    expect(checkInErrorView(err(404, 'resource.not-found', 'Booking not found'), ORION)).toMatchObject({
      message: 'This booking no longer exists.',
      refetch: true,
    });
    expect(checkInErrorView(err(0, null, null), ORION)?.message).toBe(
      "Can't reach SpacePulse. You may not be checked in yet. Try again.",
    );
    expect(checkInErrorView(err(500, 'server.error', 'boom'), ORION)?.message).toBe(
      'Check-in failed. Your booking is unchanged. Try again.',
    );
    expect(checkInErrorView(err(429, 'request.rate-limited', null, 7), ORION)).toMatchObject({
      message: 'Too many requests. Try again in a moment.',
      cooldownMs: 7000,
    });
    expect(checkInErrorView(err(429, 'request.rate-limited', null), ORION)?.cooldownMs).toBe(5000);
    expect(checkInErrorView(new ApiError('unauthorized', 401, 'auth.required', null, null), ORION)).toBeNull();
  });
});
