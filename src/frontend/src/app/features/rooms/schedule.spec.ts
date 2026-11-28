import { scheduleItem } from '../../testing/booking-fixtures';
import { buildSchedule, canCancelOnBehalf, scheduleWindow } from './schedule';

const D = '2026-12-01'; // Tue, CET (UTC+1)
const NOW = new Date('2026-11-30T08:02:00Z');

describe('schedule rows (room-discovery v2 §6.2, US-003-AC6)', () => {
  it('R3 window is 07:00–22:00 local in UTC', () => {
    expect(scheduleWindow(D)).toEqual({ fromUtc: '2026-12-01T06:00:00.000Z', toUtc: '2026-12-01T21:00:00.000Z' });
  });

  it('empty day → a single "Available 07:00–22:00" row', () => {
    const view = buildSchedule([], D, NOW);
    expect(view.segments.map((s) => s.label)).toEqual(['Available 07:00–22:00']);
    expect(view.isToday).toBe(false);
  });

  it("other user's booking is 'Booked 10:00–11:00' without details; own booking uses isOwn", () => {
    const view = buildSchedule(
      [
        scheduleItem({ startUtc: '2026-12-01T09:00:00Z', endUtc: '2026-12-01T10:00:00Z' }),
        scheduleItem({
          bookingId: 'own-1',
          startUtc: '2026-12-01T13:00:00Z',
          endUtc: '2026-12-01T14:00:00Z',
          title: 'Sprint review',
          bookerDisplayName: 'Emma',
          isOwn: true,
        }),
        scheduleItem({ startUtc: '2026-12-01T15:00:00Z', endUtc: '2026-12-01T16:00:00Z', status: 'Cancelled' }),
      ],
      D,
      NOW,
    );
    expect(view.segments.map((s) => [s.kind, s.label, s.details])).toEqual([
      ['available', 'Available 07:00–10:00', null],
      ['booked', 'Booked 10:00–11:00', null],
      ['available', 'Available 11:00–14:00', null],
      ['own', 'Your booking 14:00–15:00', 'Sprint review'],
      ['available', 'Available 15:00–22:00', null],
    ]);
    expect(view.hasOwn).toBe(true);
  });

  it('isOwn=false with a display name (FacilityManager view) is never "Your booking"', () => {
    const view = buildSchedule(
      [
        scheduleItem({
          bookingId: 'b1',
          startUtc: '2026-12-01T09:00:00Z',
          endUtc: '2026-12-01T10:00:00Z',
          title: 'Sprint review',
          bookerDisplayName: 'Felix',
        }),
      ],
      D,
      NOW,
    );
    expect(view.segments[1]).toMatchObject({ kind: 'booked', label: 'Booked 10:00–11:00', details: 'Sprint review · Felix' });
  });

  it('back-to-back bookings produce no zero-length gap (US-005-AC2)', () => {
    const view = buildSchedule(
      [
        scheduleItem({ startUtc: '2026-12-01T09:00:00Z', endUtc: '2026-12-01T10:00:00Z' }),
        scheduleItem({ startUtc: '2026-12-01T10:00:00Z', endUtc: '2026-12-01T11:00:00Z' }),
      ],
      D,
      NOW,
    );
    expect(view.segments.map((s) => s.label)).toEqual([
      'Available 07:00–10:00',
      'Booked 10:00–11:00',
      'Booked 11:00–12:00',
      'Available 12:00–22:00',
    ]);
  });

  it('today starts at the current slot; after 21:45 the day is over', () => {
    const today = buildSchedule([], '2026-11-30', new Date('2026-11-30T12:20:00Z')); // 13:20 Vienna
    expect(today.isToday).toBe(true);
    expect(today.earlierPassed).toBe(true);
    expect(today.segments.map((s) => s.label)).toEqual(['Available 13:15–22:00']);
    expect(buildSchedule([], '2026-11-30', new Date('2026-11-30T20:50:00Z')).dayOver).toBe(true);
    expect(buildSchedule([], '2026-11-30', new Date('2026-11-30T20:45:00Z')).dayOver).toBe(false);
  });

  it('UX-F2-06: "Earlier times today have passed" only once the current slot is after 07:00', () => {
    const early = buildSchedule([], '2026-11-30', new Date('2026-11-30T05:10:00Z')); // 06:10 Vienna
    expect(early.isToday).toBe(true);
    expect(early.earlierPassed).toBe(false);
    expect(early.segments.map((s) => s.label)).toEqual(['Available 07:00–22:00']);
    expect(buildSchedule([], '2026-11-30', new Date('2026-11-30T06:00:00Z')).earlierPassed).toBe(false); // 07:00
    expect(buildSchedule([], '2026-11-30', new Date('2026-11-30T06:15:00Z')).earlierPassed).toBe(true); // 07:15
    expect(buildSchedule([], '2026-12-01', new Date('2026-11-30T12:00:00Z')).earlierPassed).toBe(false);
  });

  it('FacilityManager cancel: other user, Confirmed, bookingId, not started (US-006-AC3/AC4)', () => {
    const item = scheduleItem({ bookingId: 'b1', startUtc: '2026-12-01T09:00:00Z', endUtc: '2026-12-01T10:00:00Z' });
    expect(canCancelOnBehalf(item, 'FacilityManager', NOW)).toBe(true);
    expect(canCancelOnBehalf(item, 'Employee', NOW)).toBe(false);
    expect(canCancelOnBehalf({ ...item, isOwn: true }, 'FacilityManager', NOW)).toBe(false);
    expect(canCancelOnBehalf({ ...item, bookingId: undefined }, 'FacilityManager', NOW)).toBe(false);
    expect(canCancelOnBehalf({ ...item, status: 'CheckedIn' }, 'FacilityManager', NOW)).toBe(false);
    expect(canCancelOnBehalf(item, 'FacilityManager', new Date('2026-12-01T09:00:00Z'))).toBe(false);
  });
});
