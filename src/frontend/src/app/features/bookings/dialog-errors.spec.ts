import { ApiError, ApiErrorKind, kindForStatus } from '../../core/http/api-error';
import { bookingErrorView, cancelErrorView } from './dialog-errors';

function apiError(status: number, code: string | null = null, detail: string | null = null): ApiError {
  return new ApiError(kindForStatus(status) as ApiErrorKind, status, code, detail, null);
}

describe('bookingErrorView (room-discovery v2 §5.4, UX-BK-07/08)', () => {
  it('409 room-conflict: server detail as heading, refresh, only "Show available rooms"', () => {
    expect(bookingErrorView(apiError(409, 'booking.room-conflict', 'Room already booked'), 'Vega')).toEqual({
      heading: 'Room already booked',
      body: 'Someone booked Vega for this time a moment ago. Pick another time or room.',
      primary: 'show-available',
      back: false,
      myBookings: false,
      refresh: true,
      cooldownMs: 0,
    });
  });

  it('409 user-overlap / limit-reached: detail or fallback, View my bookings + Back, Confirm hidden', () => {
    const overlap = bookingErrorView(apiError(409, 'booking.user-overlap'), 'Vega');
    expect(overlap).toMatchObject({
      heading: 'You already have a booking at this time',
      body: "You can't hold two bookings that overlap.",
      primary: null,
      back: true,
      myBookings: true,
    });
    const limit = bookingErrorView(apiError(409, 'booking.limit-reached', 'You can have at most 5 upcoming bookings'), 'Vega');
    expect(limit).toMatchObject({
      heading: 'You can have at most 5 upcoming bookings',
      body: 'Cancel a booking you no longer need, then try again.',
      myBookings: true,
    });
    expect(bookingErrorView(apiError(409, 'booking.limit-reached'), 'Vega').heading).toBe(
      'You already have 5 upcoming bookings',
    );
  });

  it.each([
    ['booking.capacity-exceeded', 'Room capacity is 4', 'Search again with fewer people or choose a larger room.'],
    ['booking.duration-out-of-range', 'Duration must be between 15 minutes and 4 hours', 'Change the time in the search and try again.'],
    ['booking.outside-horizon', 'Bookings are possible up to 14 days ahead', 'Change the time in the search and try again.'],
    ['booking.outside-bookable-hours', 'Bookable hours are 07:00–22:00', 'Change the time in the search and try again.'],
    ['booking.start-in-past', 'Bookings cannot start before the current 15-minute slot', 'Change the time in the search and try again.'],
    ['booking.misaligned', 'Start and end must be on 15-minute boundaries', 'Change the time in the search and try again.'],
  ])('400 %s shows the server detail verbatim', (code, detail, body) => {
    expect(bookingErrorView(apiError(400, code, detail), 'Vega')).toMatchObject({
      heading: detail,
      body,
      primary: null,
      back: true,
      myBookings: false,
    });
  });

  it('400 validation.failed without detail → fallback heading', () => {
    expect(bookingErrorView(apiError(400, 'validation.failed'), 'Vega').heading).toBe("This time can't be booked");
  });

  it('403, 404, 429, 5xx and network rows', () => {
    expect(bookingErrorView(apiError(403, 'auth.forbidden'), 'Vega')).toMatchObject({
      heading: "You can't book this room",
      back: true,
    });
    expect(bookingErrorView(apiError(404, 'resource.not-found', 'Room not found'), 'Vega')).toMatchObject({
      heading: 'This room no longer exists',
      body: 'The results are refreshed.',
      refresh: true,
      back: true,
    });
    expect(bookingErrorView(apiError(429), 'Vega')).toMatchObject({
      heading: 'Too many requests',
      primary: 'confirm',
      cooldownMs: 5000,
    });
    expect(bookingErrorView(apiError(500, 'server.error'), 'Vega')).toMatchObject({
      heading: 'Booking failed',
      body: 'Something went wrong on our side. Your booking was not saved. Try again.',
      primary: 'retry',
      back: true,
    });
    expect(bookingErrorView(apiError(0), 'Vega')).toMatchObject({
      heading: "Can't reach SpacePulse",
      body: 'Your booking may or may not have been saved. Check My bookings before trying again.',
      primary: 'retry',
      back: false,
      myBookings: true,
    });
  });
});

describe('cancelErrorView (my-bookings v2 §6, room-discovery v2 §6.3)', () => {
  it('409 invalid-state: detail or fallback, reload, only Close', () => {
    expect(cancelErrorView(apiError(409, 'booking.invalid-state', 'Booking has already started'), 'own')).toEqual({
      message: 'Booking has already started',
      fieldError: null,
      primary: null,
      reload: true,
      cooldownMs: 0,
    });
    expect(cancelErrorView(apiError(409, 'booking.invalid-state'), 'on-behalf').message).toBe(
      "This booking has already started and can't be cancelled.",
    );
  });

  it('403, 404, network, 5xx, 429 and reason-required', () => {
    expect(cancelErrorView(apiError(403, 'auth.forbidden'), 'own')).toMatchObject({
      message: 'You can only change your own bookings.',
      primary: null,
    });
    expect(cancelErrorView(apiError(404, 'resource.not-found'), 'own')).toMatchObject({
      message: 'This booking no longer exists.',
      reload: true,
    });
    expect(cancelErrorView(apiError(0), 'own')).toMatchObject({
      message: "Can't reach SpacePulse. Your booking may be unchanged. Try again.",
      primary: 'retry',
    });
    expect(cancelErrorView(apiError(0), 'on-behalf').message).toBe("Can't reach SpacePulse. Nothing was changed. Try again.");
    expect(cancelErrorView(apiError(503), 'own').message).toBe('Cancelling failed. Your booking is unchanged. Try again.');
    expect(cancelErrorView(apiError(500), 'on-behalf').message).toBe('Cancelling failed. Nothing was changed. Try again.');
    expect(cancelErrorView(apiError(429), 'own')).toMatchObject({ primary: 'cancel', cooldownMs: 5000 });
    expect(cancelErrorView(apiError(400, 'booking.cancel-reason-required'), 'on-behalf')).toMatchObject({
      message: null,
      fieldError: 'Enter a reason for cancelling',
    });
  });
});
