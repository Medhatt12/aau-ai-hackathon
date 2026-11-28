import { ApiError } from '../../core/http/api-error';

/** Seconds before "Confirm booking" / "Cancel booking" is enabled again after a 429 (§5.4, §6). */
export const RATE_LIMIT_COOLDOWN_MS = 5_000;

export type BookingPrimaryAction = 'confirm' | 'retry' | 'show-available' | null;

/** View model of the DialogError inside the BookingDialog (room-discovery-and-booking.md v2 §5.4). */
export interface BookingErrorView {
  readonly heading: string;
  readonly body: string | null;
  /** Primary button after the error (`null` = Confirm hidden). */
  readonly primary: BookingPrimaryAction;
  /** "Back to results" shown. */
  readonly back: boolean;
  /** "View my bookings" link shown. */
  readonly myBookings: boolean;
  /** Re-run the last search in the background (US-005, §7). */
  readonly refresh: boolean;
  /** Primary stays `aria-disabled` for this long (429). */
  readonly cooldownMs: number;
}

const CHANGE_TIME = 'Change the time in the search and try again.';

function view(partial: Partial<BookingErrorView> & Pick<BookingErrorView, 'heading'>): BookingErrorView {
  return { body: null, primary: null, back: true, myBookings: false, refresh: false, cooldownMs: 0, ...partial };
}

/** Maps a failed B1 to the dialog copy and actions. Server `detail` is shown verbatim for `booking.*` codes. */
export function bookingErrorView(error: ApiError, roomName: string): BookingErrorView {
  const detail = error.detail;
  if (error.kind === 'network') {
    return view({
      heading: "Can't reach SpacePulse",
      body: 'Your booking may or may not have been saved. Check My bookings before trying again.',
      primary: 'retry',
      back: false,
      myBookings: true,
    });
  }
  if (error.kind === 'rate-limited') {
    return view({
      heading: 'Too many requests',
      body: 'Try again in a moment.',
      primary: 'confirm',
      cooldownMs: RATE_LIMIT_COOLDOWN_MS,
    });
  }
  if (error.kind === 'server') {
    return view({
      heading: 'Booking failed',
      body: 'Something went wrong on our side. Your booking was not saved. Try again.',
      primary: 'retry',
    });
  }
  switch (error.code) {
    case 'booking.room-conflict':
      return view({
        heading: detail ?? 'Room already booked',
        // PO-DEC-ITER01-8 (binding copy); results are still refreshed in the background.
        body: `Someone booked ${roomName} for this time a moment ago. Pick another time or room.`,
        primary: 'show-available',
        back: false,
        refresh: true,
      });
    case 'booking.user-overlap':
      return view({
        heading: detail ?? 'You already have a booking at this time',
        body: "You can't hold two bookings that overlap.",
        myBookings: true,
      });
    case 'booking.limit-reached':
      return view({
        heading: detail ?? 'You already have 5 upcoming bookings',
        body: 'Cancel a booking you no longer need, then try again.',
        myBookings: true,
      });
    case 'booking.capacity-exceeded':
      return view({
        heading: detail ?? 'Room capacity exceeded',
        body: 'Search again with fewer people or choose a larger room.',
      });
    case 'resource.not-found':
      return view({ heading: 'This room no longer exists', body: 'The results are refreshed.', refresh: true });
    default:
      break;
  }
  if (error.kind === 'forbidden') {
    return view({ heading: "You can't book this room", body: detail });
  }
  // booking.duration-out-of-range, booking.outside-horizon, booking.misaligned, booking.start-in-past,
  // booking.outside-bookable-hours, validation.failed and any other 4xx: server detail + change-time hint.
  return view({ heading: detail ?? "This time can't be booked", body: CHANGE_TIME });
}

// ---------- Cancel (my-bookings v2 §6, room-discovery v2 §6.3) ----------

/** `own` = My bookings (no reason); `on-behalf` = FacilityManager cancelling another user's booking. */
export type CancelVariant = 'own' | 'on-behalf';

export interface CancelErrorView {
  /** Message for the DialogError, or null when the error is a field error. */
  readonly message: string | null;
  /** Field error on the Reason textarea (on-behalf variant). */
  readonly fieldError: string | null;
  /** Primary after the error: 'cancel' (enabled again), 'retry', or null (only Close remains). */
  readonly primary: 'cancel' | 'retry' | null;
  /** Re-fetch the list / schedule. */
  readonly reload: boolean;
  readonly cooldownMs: number;
}

export const REASON_REQUIRED = 'Enter a reason for cancelling';

export function cancelErrorView(error: ApiError, variant: CancelVariant): CancelErrorView {
  const base: CancelErrorView = { message: null, fieldError: null, primary: null, reload: false, cooldownMs: 0 };
  if (error.kind === 'network') {
    return {
      ...base,
      message:
        variant === 'own'
          ? "Can't reach SpacePulse. Your booking may be unchanged. Try again."
          : "Can't reach SpacePulse. Nothing was changed. Try again.",
      primary: 'retry',
    };
  }
  if (error.kind === 'rate-limited') {
    return {
      ...base,
      message: 'Too many requests. Try again in a moment.',
      primary: 'cancel',
      cooldownMs: RATE_LIMIT_COOLDOWN_MS,
    };
  }
  if (error.kind === 'server') {
    return {
      ...base,
      message:
        variant === 'own'
          ? 'Cancelling failed. Your booking is unchanged. Try again.'
          : 'Cancelling failed. Nothing was changed. Try again.',
      primary: 'retry',
    };
  }
  switch (error.code) {
    case 'booking.cancel-reason-required':
      return { ...base, fieldError: REASON_REQUIRED, primary: 'cancel' };
    case 'booking.invalid-state':
      return {
        ...base,
        message: error.detail ?? "This booking has already started and can't be cancelled.",
        reload: true,
      };
    case 'resource.not-found':
      return { ...base, message: 'This booking no longer exists.', reload: true };
    default:
      break;
  }
  if (error.kind === 'forbidden') return { ...base, message: 'You can only change your own bookings.' };
  return { ...base, message: error.detail ?? 'Cancelling failed. Try again.', primary: 'retry' };
}
