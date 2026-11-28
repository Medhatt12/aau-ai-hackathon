import { RoomStatus } from '../../contracts/rest-spacepulse-api-v1';
import { isRoomStatus } from '../../core/realtime/live-hub';
import { formatOrgClock, formatOrgClockSeconds, localDateOf } from '../../shared/time/org-time';
import { IconName } from '../../shared/ui/icon';

// ---------------------------------------------------------------------------------------------------------------
// Reducer — contract client obligations C1–C3 (signalr-room-status-v1 §3, feat-003-004 design §6.4)
// ---------------------------------------------------------------------------------------------------------------

export type RoomMap = ReadonlyMap<string, RoomStatus>;

/**
 * C2: apply `next` only when its `sequence` is higher than the known one (order-tolerant, idempotent).
 * C3: the whole room state is replaced. Returns the same map instance when the message is ignored.
 */
export function applyRoom(rooms: RoomMap, next: RoomStatus): RoomMap {
  const known = rooms.get(next.roomId);
  if (known && next.sequence <= known.sequence) return rooms;
  const updated = new Map(rooms);
  updated.set(next.roomId, stripEnvelope(next));
  return updated;
}

/**
 * C1: the snapshot defines the room set; per room the higher sequence wins (a push applied before the snapshot
 * is never rolled back); then pushes buffered while the snapshot was in flight are applied (C2).
 */
export function applySnapshot(current: RoomMap, snapshot: readonly unknown[], buffered: readonly RoomStatus[]): RoomMap {
  const next = new Map<string, RoomStatus>();
  for (const item of snapshot) {
    if (!isRoomStatus(item)) continue;
    const known = current.get(item.roomId);
    next.set(item.roomId, known && known.sequence > item.sequence ? known : stripEnvelope(item));
  }
  let rooms: RoomMap = next;
  for (const push of buffered) {
    if (rooms.has(push.roomId)) rooms = applyRoom(rooms, push);
  }
  return rooms;
}

/** Hub payloads carry `contractVersion` / `pushedAtUtc`; the stored room state is the plain `RoomStatus`. */
function stripEnvelope(room: RoomStatus): RoomStatus {
  return {
    roomId: room.roomId,
    name: room.name,
    capacity: room.capacity,
    sequence: room.sequence,
    booking: room.booking,
    occupancy: room.occupancy,
    energy: room.energy ?? null,
  };
}

/** Fixed positions: sorted by name (locale compare), never by status (board §10). */
export function sortedRooms(rooms: RoomMap): RoomStatus[] {
  return [...rooms.values()].sort((a, b) => a.name.localeCompare(b.name) || a.roomId.localeCompare(b.roomId));
}

// ---------------------------------------------------------------------------------------------------------------
// View derivation — live-status-board v2 §4–§7, design-system v1.4 honesty rule
// ---------------------------------------------------------------------------------------------------------------

export type HeadlineKind = 'free' | 'occupied' | 'reserved' | 'unknown';
export type HeadlineLabel = 'Free' | 'Occupied' | 'Booked' | 'Checked-in' | 'Unknown';

export interface Headline {
  readonly kind: HeadlineKind;
  readonly label: HeadlineLabel;
  readonly icon: IconName;
  /** Reason text next to "Unknown" (§5.3); null otherwise. */
  readonly reason: string | null;
}

export interface TileContext {
  /** Live updates paused (§8) — every headline is Unknown "Live updates paused". */
  readonly paused: boolean;
  /** Client clock corrected by the R4 `generatedAtUtc` offset (§5.2). */
  readonly serverNowMs: number;
  readonly staleThresholdSeconds: number;
  /** "Data as of" instant for the paused " (as of hh:mm:ss)" suffix of the Booking value. */
  readonly asOf: Date | null;
}

export interface TileView {
  readonly roomId: string;
  readonly name: string;
  readonly capacity: string;
  /** `null` ⇒ no evidence badge (room without sensor). */
  readonly evidence: string | null;
  readonly headline: Headline;
  readonly booking: string;
  readonly occupancy: string;
  readonly occupancyUnknown: boolean;
  readonly updated: { readonly iso: string; readonly text: string } | null;
  readonly unconfirmed: boolean;
  /** Counted in "{r} of {s} sensors reporting" (`unknownReason ≠ NoSensor`). */
  readonly hasSensor: boolean;
  readonly sequence: number;
}

export const UNCONFIRMED_MARKER = 'Unconfirmed — sensor unknown';
export const PAUSED_REASON = 'Live updates paused';

const HEADLINES: Readonly<Record<Exclude<HeadlineLabel, 'Unknown'>, Headline>> = {
  Free: { kind: 'free', label: 'Free', icon: 'circle-check', reason: null },
  Occupied: { kind: 'occupied', label: 'Occupied', icon: 'circle-dot', reason: null },
  Booked: { kind: 'reserved', label: 'Booked', icon: 'calendar-clock', reason: null },
  'Checked-in': { kind: 'reserved', label: 'Checked-in', icon: 'calendar-check', reason: null },
};

const unknown = (reason: string): Headline => ({ kind: 'unknown', label: 'Unknown', icon: 'circle-help', reason });

/** Time of the last applied occupancy message: `receivedAtUtc`, fallback `lastUpdatedUtc` (§4 row 8). */
function dataTime(room: RoomStatus): string | null {
  const value = room.occupancy.receivedAtUtc ?? room.occupancy.lastUpdatedUtc;
  return value && !Number.isNaN(Date.parse(value)) ? value : null;
}

/**
 * Effective occupancy (§5.1 row 1 / §5.2): the server state, but a known state older than the stale threshold
 * (or without any time) becomes Unknown. Unrecognised states are Unknown "No data" (row 6).
 */
function effectiveOccupancy(room: RoomStatus, ctx: TileContext): { state: string; reason: string | null } {
  const state = room.occupancy.state;
  const time = dataTime(room);
  if (state === 'Unknown') return { state, reason: unknownReasonText(room.occupancy.unknownReason, time) };
  if (state !== 'Occupied' && state !== 'Vacant') return { state: 'Unknown', reason: 'No data' };
  if (time === null) return { state: 'Unknown', reason: 'No data' };
  if (ctx.serverNowMs - Date.parse(time) > ctx.staleThresholdSeconds * 1000) {
    return { state: 'Unknown', reason: `No data since ${formatOrgClockSeconds(time)}` };
  }
  return { state, reason: null };
}

/** §5.3. `SensorUnknown` (contract ITER-02-A1) has no UX copy yet → "No data" (unrecognised row). */
function unknownReasonText(reason: string | null, time: string | null): string {
  switch (reason) {
    case 'NoSensor':
      return 'No sensor';
    case 'Stale':
      return time ? `No data since ${formatOrgClockSeconds(time)}` : 'No data yet';
    case 'DeviceOffline':
      return time ? `Sensor offline · last data ${formatOrgClockSeconds(time)}` : 'Sensor offline';
    default:
      return 'No data';
  }
}

/** §5.1 — first matching row wins. Free only for fresh Vacant + booking Free + not paused (honesty rule). */
export function headlineFor(room: RoomStatus, ctx: TileContext): Headline {
  if (ctx.paused) return unknown(PAUSED_REASON);
  const occupancy = effectiveOccupancy(room, ctx);
  if (occupancy.state === 'Unknown') return unknown(occupancy.reason ?? 'No data');
  if (occupancy.state === 'Occupied') return HEADLINES.Occupied;
  const now = room.booking.now;
  if (now === 'CheckedIn') return HEADLINES['Checked-in'];
  if (now === 'Booked') return HEADLINES.Booked;
  if (now === 'Free') return HEADLINES.Free;
  return unknown('No data');
}

function bookingText(room: RoomStatus, serverNowMs: number): string {
  const { now, currentUntilUtc, nextStartUtc } = room.booking;
  const valid = (v: string | null): v is string => !!v && !Number.isNaN(Date.parse(v));
  switch (now) {
    case 'Booked':
    case 'CheckedIn': {
      const label = now === 'Booked' ? 'Booked' : 'Checked-in';
      return valid(currentUntilUtc) ? `${label} until ${formatOrgClock(currentUntilUtc)}` : label;
    }
    case 'Free':
      return valid(nextStartUtc) && localDateOf(new Date(nextStartUtc)) === localDateOf(new Date(serverNowMs))
        ? `Free · next ${formatOrgClock(nextStartUtc)}`
        : 'Free';
    default:
      return 'Status unknown';
  }
}

export function deriveTile(room: RoomStatus, ctx: TileContext): TileView {
  const time = dataTime(room);
  const occupancy = effectiveOccupancy(room, ctx);
  const occupancyWord = occupancy.state === 'Occupied' || occupancy.state === 'Vacant' ? occupancy.state : 'Unknown';
  let booking = bookingText(room, ctx.serverNowMs);
  let occupancyText = occupancyWord;
  if (ctx.paused) {
    if (ctx.asOf) booking += ` (as of ${formatOrgClockSeconds(ctx.asOf)})`;
    const occAsOf = time ?? ctx.asOf;
    if (occAsOf) occupancyText += ` (as of ${formatOrgClockSeconds(occAsOf)})`;
  }
  const evidence = room.occupancy.evidenceClass;
  return {
    roomId: room.roomId,
    name: room.name,
    capacity: `Capacity ${room.capacity}`,
    evidence: typeof evidence === 'string' ? evidence : null,
    headline: headlineFor(room, ctx),
    booking,
    occupancy: occupancyText,
    occupancyUnknown: occupancyWord === 'Unknown',
    updated: time ? { iso: time, text: formatOrgClockSeconds(time) } : null,
    unconfirmed: room.booking.unconfirmed === true && room.booking.now === 'Booked',
    hasSensor: room.occupancy.unknownReason !== 'NoSensor',
    sequence: room.sequence,
  };
}

/** §7 summary line: counts by headline (zeros kept) + sensor coverage. */
export function summaryLine(tiles: readonly TileView[]): string {
  const count = (label: HeadlineLabel): number => tiles.filter((t) => t.headline.label === label).length;
  const sensors = tiles.filter((t) => t.hasSensor);
  const reporting = sensors.filter((t) => !t.occupancyUnknown).length;
  return (
    `${count('Free')} Free · ${count('Occupied')} Occupied · ${count('Booked')} Booked · ` +
    `${count('Checked-in')} Checked-in · ${count('Unknown')} Unknown · ${reporting} of ${sensors.length} sensors reporting`
  );
}

/** One headline change phrase for the opt-in summary (§10): "Orion now Free", "Polaris now Unknown, sensor offline". */
export function changePhrase(tile: TileView): string {
  const { label, reason } = tile.headline;
  if (label !== 'Unknown' || !reason) return `${tile.name} now ${label}`;
  const short = reason.split(' · ')[0]; // "Sensor offline · last data 10:05:12" → "Sensor offline"
  return `${tile.name} now Unknown, ${short.charAt(0).toLowerCase()}${short.slice(1)}`;
}

/** "Live status: Orion now Free. Lyra now Occupied." — max 3 rooms, then ", and 2 more." */
export function changeSummary(phrases: readonly string[]): string {
  const shown = phrases.slice(0, 3);
  const rest = phrases.length - shown.length;
  return rest > 0 ? `Live status: ${shown.join('. ')}, and ${rest} more.` : `Live status: ${shown.join('. ')}.`;
}
