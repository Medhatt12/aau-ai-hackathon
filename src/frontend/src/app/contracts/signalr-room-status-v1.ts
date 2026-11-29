/**
 * Hand-written mirror of contract `signalr:room-status@v1`
 * (docs/architecture/contracts/signalr-room-status-v1.md, Accepted ITER-02-A1; v1.1 ITER-03-A1 adds
 * `RoomStatus.noise`, pushed via `RoomStatusChanged` on the `RoomNoiseUpdated` trigger — no new hub method;
 * v1.2 ITER-04-A1 defines `RoomStatus.energy` (`RoomEnergy | null`), pushed via `RoomStatusChanged` on the
 * server-side `RoomModeChanged` trigger — again no new hub method, `contractVersion` stays 1).
 * Server → client only; no client-callable hub methods (G5). Unknown properties and methods are ignored (C6).
 * Do not add fields that are not in the contract.
 */
import { Booking, RoomStatus, Timers } from './rest-spacepulse-api-v1';

/** Same origin; WebSockets only with `skipNegotiation` (ADR-0005 amendment). */
export const ROOM_STATUS_HUB_PATH = '/hubs/v1/room-status';

export const ROOM_STATUS_CONTRACT_VERSION = 1;

/** Client timeouts (contract header): server timeout 10 s, keep-alive 5 s. */
export const HUB_SERVER_TIMEOUT_MS = 10_000;
export const HUB_KEEP_ALIVE_MS = 5_000;

/** Server → client method names (§2). */
export const RoomStatusHubMethods = {
  /** group `board` — payload `RoomStatusChangedMessage` */
  roomStatusChanged: 'RoomStatusChanged',
  /** group `user:{userId}` (the booker) — payload `MyBookingChangedMessage` */
  myBookingChanged: 'MyBookingChanged',
  /** group `board` — payload `SettingsChangedMessage` (reserved, not emitted in ITER-02) */
  settingsChanged: 'SettingsChanged',
} as const;

/** `RoomStatusChanged`: the full `RoomStatus` (C3) plus envelope members. */
export interface RoomStatusChangedMessage extends RoomStatus {
  readonly contractVersion: number;
  readonly pushedAtUtc: string;
}

/** `Completed` is reserved (not emitted); `ReleasedEarly` only with US-013. */
export type MyBookingChangedReason =
  | 'Created'
  | 'Cancelled'
  | 'CheckedIn'
  | 'AutoReleased'
  | 'Unconfirmed'
  | 'ReleasedEarly'
  | 'Completed';

/** `MyBookingChanged` (sent only to the booker, also when a FacilityManager acted). */
export interface MyBookingChangedMessage {
  readonly contractVersion: number;
  readonly booking: Booking;
  readonly reason: MyBookingChangedReason | (string & {});
  readonly pushedAtUtc: string;
}

/** `SettingsChanged` — REST S1 `Timers` shape (reserved). */
export type SettingsChangedMessage = Timers & { readonly contractVersion?: number };
