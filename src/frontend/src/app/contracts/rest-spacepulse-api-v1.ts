/**
 * Hand-written mirror of contract `rest:spacepulse-api@v1`
 * (docs/architecture/contracts/rest-api-v1.md, revision v1.2 ITER-04-A1). Only the resources consumed by the
 * SPA are modelled (ITER-00: A1–A3, R1, D1; ITER-01: R2, R3, B1, B2, B4; ITER-02: S1, R4, B5; ITER-04: E1, E2,
 * `RoomStatus.energy`).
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
  /** S1 `GET /settings/timers` */
  settingsTimers: `${API_BASE}/settings/timers`,
  /** R1 `GET /rooms` */
  rooms: `${API_BASE}/rooms`,
  /** R4 `GET /rooms/status` — board snapshot (resync for `signalr:room-status@v1`) */
  roomsStatus: `${API_BASE}/rooms/status`,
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
  /** B5 `POST /bookings/{id}/check-in` `{}` */
  checkIn: (bookingId: string): string => `${API_BASE}/bookings/${encodeURIComponent(bookingId)}/check-in`,
  /** D1 `GET /devices` (FacilityManager) */
  devices: `${API_BASE}/devices`,
  /** E1 `GET /sustainability/today` (FacilityManager; v1.2) */
  sustainabilityToday: `${API_BASE}/sustainability/today`,
  /** E2 `GET /settings/eco-timers` (any role; v1.2) */
  settingsEcoTimers: `${API_BASE}/settings/eco-timers`,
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

/** `Booking.checkIn` (ITER-02-A1). Manual: request time; Presence: backend receipt of the Occupied message. */
export interface CheckIn {
  readonly atUtc: string;
  readonly method: 'Manual' | 'Presence';
}

/** `Booking.ghost` (ITER-02-A1) — set once at grace expiry; `Overturned` reserved (FEAT-006). */
export interface Ghost {
  readonly classification: 'Verified' | 'Unverified' | 'Overturned';
  readonly evaluatedAtUtc: string;
}

/** `Booking.checkInWindow` — fixed at creation. */
export interface CheckInWindow {
  readonly opensAtUtc: string;
  readonly graceExpiresAtUtc: string;
}

/** S1 `Timers` (values in seconds). `overrides` = names of values differing from the defaults. */
export interface Timers {
  readonly timeZone: string;
  readonly checkInLeadSeconds: number;
  readonly gracePeriodSeconds: number;
  readonly staleThresholdSeconds: number;
  readonly overrides: readonly string[];
}

/** `RoomStatus.booking.now` (V-13). */
export type BookingNow = 'Free' | 'Booked' | 'CheckedIn';
export type OccupancyState = 'Occupied' | 'Vacant' | 'Unknown';
export type UnknownReason = 'NoSensor' | 'Stale' | 'DeviceOffline' | 'SensorUnknown';

/**
 * `RoomStatus` (R4 item; identical to the `RoomStatusChanged` hub payload). Optional members are always
 * present and `null` when absent. Enum-typed members are widened with `string` where the SPA must render
 * unrecognised values as "unknown" (forward compatibility, C6) — never trust them to be in the union.
 */
export interface RoomStatus {
  readonly roomId: string;
  readonly name: string;
  readonly capacity: number;
  /** Per-room, strictly increasing; opaque (fits a JS safe integer). */
  readonly sequence: number;
  readonly booking: {
    readonly now: BookingNow | (string & {});
    readonly currentUntilUtc: string | null;
    readonly nextStartUtc: string | null;
    readonly unconfirmed: boolean;
  };
  readonly occupancy: {
    readonly state: OccupancyState | (string & {});
    readonly unknownReason: UnknownReason | (string & {}) | null;
    /** `null` only for rooms without sensor (Atlas) ⇒ no badge. */
    readonly evidenceClass: EvidenceClass | (string & {}) | null;
    readonly lastUpdatedUtc: string | null;
    readonly receivedAtUtc: string | null;
  };
  /**
   * v1.1 (ITER-03-A1, US-034): always present from v1.1 backends. Optional here because a pre-v1.1 backend omits
   * it — the SPA then shows noise Unknown (never Quiet, BR-028).
   */
  readonly noise?: RoomNoise | null;
  /**
   * v1.2 (ITER-04-A1, FEAT-007): mode/state of the room's latest mode command, or `null` (room without indicator
   * device such as Atlas, or before the room's first decision). Optional because pre-v1.2 backends may omit it.
   * Always shape-checked before rendering (`deriveMode`).
   */
  readonly energy?: RoomEnergy | null;
}

/** `RoomEnergy.mode` (v1.2). */
export type EnergyMode = 'Eco' | 'Comfort';
/** `RoomEnergy.state` (v1.2) — never `Superseded` (latest command only). */
export type EnergyState = 'Pending' | 'Confirmed' | 'ConfirmedLate' | 'Unconfirmed';
/** `RoomEnergy.unconfirmedReason` (v1.2) — non-null iff `state = Unconfirmed` (kept on `ConfirmedLate`). */
export type EnergyUnconfirmedReason = 'NoAcknowledgement' | 'DeviceOffline' | 'Rejected' | 'Failed' | 'Expired';
/** `RoomEnergy.reason` (v1.2) — current BR-024 v2 rule reason. */
export type EnergyReason =
  | 'VacantNoBookingSoon'
  | 'VacantWaiting'
  | 'Occupied'
  | 'BookedNow'
  | 'BookingSoon'
  | 'SensorUnknown';

/** `RoomEnergy` (v1.2). Enum members widened with `string` — unrecognised values render as unknown (C6). */
export interface RoomEnergy {
  readonly mode: EnergyMode | (string & {});
  readonly state: EnergyState | (string & {});
  readonly unconfirmedReason: EnergyUnconfirmedReason | (string & {}) | null;
  readonly reason: EnergyReason | (string & {});
  /** Non-null iff `reason = BookingSoon`. */
  readonly nextBookingStartUtc: string | null;
  readonly decidedAtUtc: string;
  readonly confirmedAtUtc: string | null;
  /** Registry class of the indicator device (BR-018). */
  readonly evidenceClass: EvidenceClass | (string & {});
}

/** E2 `EcoTimers` (seconds; also embedded in `SustainabilityToday`). `overrides` = names differing from the defaults. */
export interface EcoTimers {
  readonly ecoVacantDelaySeconds: number;
  readonly ecoMinIntervalSeconds: number;
  readonly ecoLookaheadSeconds: number;
  readonly overrides: readonly string[];
}

/** `SustainabilityToday.roomHoursRecovered` (M-01). */
export interface RoomHoursRecovered {
  readonly hours: number;
  readonly releasedBookings: number;
  readonly autoReleased: number;
  readonly releasedEarly: number;
}

/** `SustainabilityToday.rooms[]` — device-fed rooms only (Atlas absent), sorted by name. */
export interface SustainabilityRoom {
  readonly roomId: string;
  readonly name: string;
  readonly powerDeltaKw: number;
  readonly ecoHours: number;
  readonly estimatedKwh: number;
  readonly evidenceClass: EvidenceClass | (string & {});
  readonly energy: RoomEnergy | null;
}

/**
 * E1 `SustainabilityToday` (FacilityManager). All numbers UNROUNDED — the SPA rounds half away from zero to
 * 2 decimals for display. Totals = Σ unrounded room values. Empty state: zeros, never null.
 */
export interface SustainabilityToday {
  readonly asOfUtc: string;
  readonly periodStartUtc: string;
  readonly timeZone: string;
  readonly ecoHours: number;
  readonly estimatedKwh: number;
  readonly estimatedCo2eKg: number;
  readonly powerDeltaKw: number;
  readonly emissionFactorKgPerKwh: number;
  readonly evidenceClasses: readonly (EvidenceClass | (string & {}))[];
  readonly roomHoursRecovered: RoomHoursRecovered;
  readonly rooms: readonly SustainabilityRoom[];
  readonly ecoTimers: EcoTimers;
}

/** `RoomStatus.noise.level` (v1.1): Quiet < 45.0, Normal 45.0–60.0 inclusive, Noisy > 60.0 dB(A); Unknown > 60 s. */
export type NoiseLevel = 'Quiet' | 'Normal' | 'Noisy' | 'Unknown';

/** `RoomStatus.noise` (v1.1). `levelDbA` / `calibrated` are `null` when `Unknown`; `receivedAtUtc` `null` if none. */
export interface RoomNoise {
  readonly level: NoiseLevel | (string & {});
  readonly levelDbA: number | null;
  readonly calibrated: boolean | null;
  readonly receivedAtUtc: string | null;
}

/** R4 `RoomStatusSnapshot` — all rooms sorted by name. */
export interface RoomStatusSnapshot {
  readonly generatedAtUtc: string;
  readonly rooms: readonly RoomStatus[];
}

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

/** `Booking` (B1–B5) — full contract shape. */
export interface Booking {
  readonly bookingId: string;
  readonly roomId: string;
  readonly startUtc: string;
  readonly endUtc: string;
  /** `endUtc`, or the cancel/release time for terminated bookings (AutoReleased: `min(release, endUtc)`). */
  readonly effectiveEndUtc: string;
  readonly attendees: number;
  readonly title: string | null;
  readonly status: BookingStatus;
  /** Contains `UnconfirmedSensorUnknown` iff `ghost.classification = Unverified`. */
  readonly flags: readonly (BookingFlag | (string & {}))[];
  readonly checkIn: CheckIn | null;
  readonly ghost: Ghost | null;
  readonly checkInWindow: CheckInWindow;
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
