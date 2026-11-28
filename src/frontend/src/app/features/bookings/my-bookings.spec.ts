import { booking } from '../../testing/booking-fixtures';
import {
  canCancel,
  displayStatus,
  hasStartedUncancellable,
  myBookingsWindow,
  splitSections,
  statusView,
} from './my-bookings';

const NOW = new Date('2026-11-30T08:02:00Z'); // Mon 30 Nov 09:02 Vienna

describe('my-bookings logic (my-bookings v2 §4–§5, US-006-AC1/AC2/AC4)', () => {
  it('B2 window: now − 7 d … start of today + 15 d (org zone)', () => {
    expect(myBookingsWindow(NOW)).toEqual({
      fromUtc: '2026-11-23T08:02:00.000Z',
      toUtc: '2026-12-14T23:00:00.000Z',
    });
  });

  it('splits Upcoming / Past by end and sorts ascending by start', () => {
    const later = booking({ bookingId: 'b3', startUtc: '2026-12-03T13:00:00Z', endUtc: '2026-12-03T14:00:00Z' });
    const ongoing = booking({ bookingId: 'b2', startUtc: '2026-11-30T08:00:00Z', endUtc: '2026-11-30T09:00:00Z' });
    const past = booking({
      bookingId: 'b1',
      startUtc: '2026-11-23T09:00:00Z',
      endUtc: '2026-11-23T10:00:00Z',
      status: 'Completed',
    });
    // Cancelled for next week: its effectiveEndUtc (cancel time) is in the past, but it stays Upcoming.
    const cancelled = booking({
      bookingId: 'b4',
      startUtc: '2026-12-01T09:30:00Z',
      endUtc: '2026-12-01T10:30:00Z',
      effectiveEndUtc: '2026-11-30T07:00:00Z',
      status: 'Cancelled',
    });
    const { upcoming, past: pastList } = splitSections([later, past, cancelled, ongoing], NOW);
    expect(upcoming.map((b) => b.bookingId)).toEqual(['b2', 'b4', 'b3']);
    expect(pastList.map((b) => b.bookingId)).toEqual(['b1']);
  });

  it('cancel only for Confirmed before start; started Confirmed shows the helper', () => {
    const future = booking({ bookingId: 'f', startUtc: '2026-11-30T10:00:00Z', endUtc: '2026-11-30T11:00:00Z' });
    const started = booking({ bookingId: 's', startUtc: '2026-11-30T08:00:00Z', endUtc: '2026-11-30T09:00:00Z' });
    const cancelled = { ...future, status: 'Cancelled' as const };
    expect(canCancel(future, NOW)).toBe(true);
    expect(canCancel(started, NOW)).toBe(false);
    expect(canCancel(cancelled, NOW)).toBe(false);
    expect(hasStartedUncancellable(started, NOW)).toBe(true);
    expect(hasStartedUncancellable(future, NOW)).toBe(false);
    // Exactly at start: no longer cancellable (now < start is required).
    expect(canCancel(future, new Date('2026-11-30T10:00:00Z'))).toBe(false);
  });

  it('CR-F2-04: Confirmed/CheckedIn with end ≤ now is displayed as Completed; helper only while running', () => {
    const b = booking({ bookingId: 's', startUtc: '2026-11-30T08:00:00Z', endUtc: '2026-11-30T09:00:00Z' });
    const before = new Date('2026-11-30T07:59:59Z');
    const atEnd = new Date('2026-11-30T09:00:00Z');
    expect(displayStatus(b, before)).toBe('Confirmed');
    expect(displayStatus(b, NOW)).toBe('Confirmed');
    expect(displayStatus(b, atEnd)).toBe('Completed');
    expect(displayStatus({ ...b, status: 'CheckedIn' }, NOW)).toBe('CheckedIn');
    expect(displayStatus({ ...b, status: 'CheckedIn' }, atEnd)).toBe('Completed');
    expect(displayStatus({ ...b, status: 'Cancelled' }, atEnd)).toBe('Cancelled');
    expect(hasStartedUncancellable(b, before)).toBe(false);
    expect(hasStartedUncancellable(b, NOW)).toBe(true);
    expect(hasStartedUncancellable(b, atEnd)).toBe(false);
  });

  it('status labels for every contract value and unknown values', () => {
    expect(
      ['Confirmed', 'Cancelled', 'Completed', 'CheckedIn', 'ReleasedEarly', 'AutoReleased', 'Weird'].map(
        (s) => statusView(s).label,
      ),
    ).toEqual(['Confirmed', 'Cancelled', 'Completed', 'Checked in', 'Released early', 'Auto-released', 'Status unknown']);
    expect(statusView('Cancelled').icon).toBe('calendar-x');
  });
});
