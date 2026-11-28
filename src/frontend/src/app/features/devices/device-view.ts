import { Device, DeviceConnection, Room } from '../../contracts/rest-spacepulse-api-v1';

/** Client safety rule: list not refreshed for > 30 s → every row Unknown (spec "Stale real-time data"). */
export const STALE_AFTER_MS = 30_000;
/** D1 polling interval (orchestrator decision, no SignalR in ITER-00). */
export const POLL_INTERVAL_MS = 10_000;
/** LastSeen re-render interval (5 s steps). */
export const TICK_MS = 5_000;

export interface DeviceRow {
  readonly deviceId: string;
  readonly roomName: string;
  /** Raw evidence value; mapped verbatim by EvidenceBadge (unknown → "Source unknown"). */
  readonly evidenceClass: string | null;
  /** Effective connection shown to the user (stale → Unknown). */
  readonly connection: DeviceConnection;
  readonly lastSeenUtc: string | null;
}

export interface DeviceSummary {
  readonly total: number;
  readonly online: number;
  readonly offline: number;
  readonly unknown: number;
}

const SORT_RANK: Readonly<Record<DeviceConnection, number>> = { Offline: 0, Unknown: 1, Online: 2 };

/** Anything not exactly `Online`/`Offline` is Unknown — never displayed as Online. */
export function normalizeConnection(value: unknown): DeviceConnection {
  return value === 'Online' || value === 'Offline' ? value : 'Unknown';
}

export function isStale(lastSuccessAt: Date | null, now: Date): boolean {
  return lastSuccessAt !== null && now.getTime() - lastSuccessAt.getTime() > STALE_AFTER_MS;
}

export function roomNameMap(rooms: readonly Room[]): ReadonlyMap<string, string> {
  return new Map(rooms.map((room) => [room.roomId, room.name]));
}

export const ROOM_MISSING = 'Not assigned';

/**
 * Room name via R1. Empty roomId, or a roomId not present in the loaded R1 list → "Not assigned".
 * If R1 could not be loaded at all (null map), the raw roomId is shown instead of claiming "Not assigned".
 */
export function roomLabel(roomId: string, roomNames: ReadonlyMap<string, string> | null): string {
  if (!roomId) return ROOM_MISSING;
  if (roomNames === null) return roomId;
  return roomNames.get(roomId) ?? ROOM_MISSING;
}

/** Maps D1 devices to display rows. */
export function toRows(
  devices: readonly Device[],
  roomNames: ReadonlyMap<string, string> | null,
  stale: boolean,
): DeviceRow[] {
  return devices.map((device) => ({
    deviceId: device.deviceId,
    roomName: roomLabel(device.roomId, roomNames),
    evidenceClass: typeof device.evidenceClass === 'string' ? device.evidenceClass : null,
    connection: stale ? 'Unknown' : normalizeConnection(device.connection),
    lastSeenUtc: device.lastSeenUtc ?? null,
  }));
}

/** Offline, then Unknown, then Online; within a group by deviceId. */
export function compareRows(a: DeviceRow, b: DeviceRow): number {
  const rank = SORT_RANK[a.connection] - SORT_RANK[b.connection];
  return rank !== 0 ? rank : a.deviceId.localeCompare(b.deviceId);
}

/** Applies a frozen display order (ids); rows not in the order are appended in sorted order. */
export function applyOrder(rows: readonly DeviceRow[], order: readonly string[]): DeviceRow[] {
  const position = new Map(order.map((id, index) => [id, index]));
  const known = rows.filter((r) => position.has(r.deviceId));
  const added = rows.filter((r) => !position.has(r.deviceId)).sort(compareRows);
  known.sort((a, b) => (position.get(a.deviceId) ?? 0) - (position.get(b.deviceId) ?? 0));
  return [...known, ...added];
}

export function summarize(rows: readonly DeviceRow[]): DeviceSummary {
  return {
    total: rows.length,
    online: rows.filter((r) => r.connection === 'Online').length,
    offline: rows.filter((r) => r.connection === 'Offline').length,
    unknown: rows.filter((r) => r.connection === 'Unknown').length,
  };
}

export function summaryText(summary: DeviceSummary): string {
  const noun = summary.total === 1 ? 'device' : 'devices';
  return `${summary.total} ${noun} · ${summary.online} online · ${summary.offline} offline · ${summary.unknown} unknown`;
}
