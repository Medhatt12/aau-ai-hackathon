import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { ApiError } from '../../core/http/api-error';
import { formatOrgClock } from '../../shared/time/org-time';
import { RATE_LIMIT_COOLDOWN_MS } from './dialog-errors';

/** CardError view for a failed B5 (my-bookings-check-in-release.md v3 §10.4.1). */
export interface CheckInErrorView {
  readonly message: string;
  /** Re-fetch B2 afterwards (card shows the server state). */
  readonly refetch: boolean;
  /** Re-evaluate the card state against the clock (clock-skew case). */
  readonly reevaluate: boolean;
  /** "Check in" stays `aria-disabled` this long (429). */
  readonly cooldownMs: number;
}

const view = (message: string, partial: Partial<CheckInErrorView> = {}): CheckInErrorView => ({
  message,
  refetch: false,
  reevaluate: false,
  cooldownMs: 0,
  ...partial,
});

/**
 * Maps a failed B5. The server `detail` is shown verbatim for `booking.*` codes (contract rule), else the
 * fallback copy. Returns `null` for 401 (shell flow, no card message).
 */
export function checkInErrorView(error: ApiError, booking: Booking): CheckInErrorView | null {
  const detail = error.code?.startsWith('booking.') ? error.detail : null;
  switch (error.kind) {
    case 'unauthorized':
      return null;
    case 'network':
      return view("Can't reach SpacePulse. You may not be checked in yet. Try again.");
    case 'server':
      return view('Check-in failed. Your booking is unchanged. Try again.');
    case 'rate-limited':
      return view('Too many requests. Try again in a moment.', {
        cooldownMs: error.retryAfterSeconds !== null ? error.retryAfterSeconds * 1000 : RATE_LIMIT_COOLDOWN_MS,
      });
    case 'forbidden':
      return view('You can only check in to your own bookings.', { refetch: true });
    case 'client':
      break;
  }
  if (error.status === 404) return view('This booking no longer exists.', { refetch: true });
  switch (error.code) {
    case 'booking.check-in-not-open':
      return view(detail ?? `Check-in opens at ${formatOrgClock(booking.checkInWindow.opensAtUtc)}.`, {
        reevaluate: true,
      });
    case 'booking.check-in-closed':
      return view(detail ?? `Check-in closed at ${formatOrgClock(booking.checkInWindow.graceExpiresAtUtc)}.`, {
        refetch: true,
      });
    case 'booking.invalid-state':
      return view(detail ?? 'This booking can no longer be checked in.', { refetch: true });
    default:
      return view(detail ?? 'Check-in failed. Your booking is unchanged. Try again.');
  }
}
