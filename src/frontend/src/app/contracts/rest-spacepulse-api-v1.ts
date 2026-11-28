/**
 * Hand-written mirror of contract `rest:spacepulse-api@v1`
 * (docs/architecture/contracts/rest-api-v1.md, revision ITER-01-A1). Only the resources consumed by the
 * SPA are modelled (ITER-00: A1–A3, R1, D1; ITER-01: R2, R3, B1, B2, B4).
 * Do not add fields that are not in the contract.
 */

export const API_BASE = '/api/v1';

/** Endpoint paths, named after contract row IDs. */
export const ApiPaths = {
  /** A1 `POST /auth/login` */
  login: `${API_BASE}/auth/login`,
  /** A2 `POST /auth/logout` */
  logout: `${API_BASE}/auth/logout`,
  /** A3 `GET /auth/me` */
  me: `${API_BASE}/auth/me`,
  /** R1 `GET /rooms` */
  rooms: `${API_BASE}/rooms`,
  /** R2 `GET /rooms/availability?startUtc=&endUtc=&attendees=` */
  availability: `${API_BASE}/rooms/availability`,
  /** R3 `GET /rooms/{roomId}/schedule?fromUtc=&toUtc=` */
  schedule: (roomId: string): string => `${API_BASE}/rooms/${encodeURIComponent(roomId)}/schedule`,
  /** B1 `POST /bookings` */
  bookings: `${API_BASE}/bookings`,
  /** B2 `GET /bookings/mine?fromUtc=&toUtc=` */
  bookingsMine: `${API_BASE}/bookings/mine`,
  /** B3 `GET /bookings/{id}` */
  booking: (bookingId: string): string => `${API_BASE}/bookings/${encodeURIComponent(bookingId)}`,
  /** B4 `POST /bookings/{id}/cancel` */
  cancelBooking: (bookingId: string): string => `${API_BASE}/bookings/${encodeURIComponent(bookingId)}/cancel`,
  /** D1 `GET /devices` (FacilityManager) */
  devices: `${API_BASE}/devices`,
} as const;

/** §4 health endpoints (outside `/api/v1`). `GET /health/live` → `text/plain` "Healthy". */
export const HealthPaths = {
  live: '/health/live',
} as const;

export type Role = 'Employee' | 'FacilityManager';

/** `Me` (A1, A3) */
export interface Me {
  readonly userId: string;
  readonly displayName: string;
  readonly role: Role;
}

/** A1 request body */
export interface LoginRequest {
  readonly email: string;
  readonly password: string;
}

/** `Room` (R1) */
export interface Room {
  readonly roomId: string;
  readonly name: string;
  readonly capacity: number;
  readonly equipment: readonly string[];
}

export type EvidenceClass = 'SIMULATED' | 'HW-PHYSICAL' | 'HW-REMOTE';
export type DeviceConnection = 'Online' | 'Offline' | 'Unknown';

/** `Device` (D1) */
export interface Device {
  readonly deviceId: string;
  readonly roomId: string;
  readonly evidenceClass: EvidenceClass;
  readonly connection: DeviceConnection;
  /** Backend receipt time of last valid message; omitted if never seen. */
  readonly lastSeenUtc?: string;
  readonly softwareVersion?: string;
}

/** `Booking.status` — derived on read (active with `endUtc ≤ now` ⇒ `Completed`). */
export type BookingStatus = 'Confirmed' | 'CheckedIn' | 'Cancelled' | 'AutoReleased' | 'ReleasedEarly' | 'Completed';

export type BookingFlag = 'UnconfirmedSensorUnknown';

/** `ScheduleItem` (R3). `bookingId`/`title`/`bookerDisplayName` are omitted (not null) unless caller is booker or FM. */
export interface ScheduleItem {
  readonly bookingId?: string;
  readonly startUtc: string;
  readonly endUtc: string;
  readonly status: BookingStatus;
  readonly title?: string;
  readonly bookerDisplayName?: string;
  /** Caller is the booker (ITER-01-A1); always present. */
  readonly isOwn: boolean;
}

/** `Booking` (B1–B4) — full contract shape; the ITER-01 UI reads only a subset. */
export interface Booking {
  readonly bookingId: string;
  readonly roomId: string;
  readonly startUtc: string;
  readonly endUtc: string;
  readonly effectiveEndUtc: string;
  readonly attendees: number;
  readonly title: string | null;
  readonly status: BookingStatus;
  readonly flags: readonly string[];
  readonly checkIn: { readonly atUtc: string; readonly method: 'Manual' | 'Presence' } | null;
  readonly ghost: {
    readonly classification: 'Verified' | 'Unverified' | 'Overturned';
    readonly evaluatedAtUtc: string;
  } | null;
  readonly checkInWindow: { readonly opensAtUtc: string; readonly graceExpiresAtUtc: string };
  readonly releaseRewardEligible: boolean | null;
  readonly cancelReason: string | null;
  readonly createdAtUtc: string;
}

/** B1 request body. `title` optional (≤ 100 chars) — omitted when empty. */
export interface CreateBookingRequest {
  readonly roomId: string;
  readonly startUtc: string;
  readonly endUtc: string;
  readonly attendees: number;
  readonly title?: string;
}

/** B4 request body. `reason` (≤ 200 chars) required when a FacilityManager cancels another user's booking. */
export interface CancelBookingRequest {
  readonly reason?: string;
}

/** RFC 9457 ProblemDetails (§3). */
export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  readonly code?: string;
  readonly traceId?: string;
  readonly errors?: Readonly<Record<string, readonly string[]>>;
}

/** Problem codes referenced by the SPA (§3). */
export type ProblemCode =
  | 'auth.required'
  | 'auth.invalid-credentials'
  | 'auth.forbidden'
  | 'auth.rate-limited'
  | 'request.origin-invalid'
  | 'request.json-required'
  | 'request.rate-limited'
  | 'request.too-large'
  | 'validation.failed'
  | 'resource.not-found'
  | 'server.error'
  | 'booking.misaligned'
  | 'booking.duration-out-of-range'
  | 'booking.start-in-past'
  | 'booking.outside-horizon'
  | 'booking.outside-bookable-hours'
  | 'booking.capacity-exceeded'
  | 'booking.cancel-reason-required'
  | 'booking.room-conflict'
  | 'booking.user-overlap'
  | 'booking.limit-reached'
  | 'booking.invalid-state'
  | 'booking.check-in-not-open'
  | 'booking.check-in-closed';
