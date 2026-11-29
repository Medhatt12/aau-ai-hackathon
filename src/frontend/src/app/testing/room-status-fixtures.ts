import { NoiseLevel, RoomEnergy, RoomNoise, RoomStatus, RoomStatusSnapshot } from '../contracts/rest-spacepulse-api-v1';
import { RoomStatusChangedMessage } from '../contracts/signalr-room-status-v1';

export interface RoomStatusOverrides {
  readonly capacity?: number;
  readonly sequence?: number;
  readonly booking?: Partial<RoomStatus['booking']>;
  readonly occupancy?: Partial<RoomStatus['occupancy']>;
  /** `undefined` ⇒ default Quiet 35 dB(A) uncalibrated; `null` here is passed through. */
  readonly noise?: RoomNoise | null;
  /** v1.2 `RoomEnergy`; default `null`. */
  readonly energy?: RoomEnergy | null;
}

/** Contract v1.1 noise value (`level` Unknown ⇒ nulls). */
export function noiseOf(level: NoiseLevel, levelDbA: number | null = null, calibrated: boolean | null = false): RoomNoise {
  return level === 'Unknown'
    ? { level, levelDbA: null, calibrated: null, receivedAtUtc: null }
    : { level, levelDbA, calibrated, receivedAtUtc: '2026-11-27T09:10:30Z' };
}

/** Contract-shaped `RoomStatus` (nulls always emitted). Default: fresh Vacant, Free, SIMULATED, noise Quiet 35 relative. */
export function roomStatus(roomId: string, name: string, overrides: RoomStatusOverrides = {}): RoomStatus {
  const base: RoomStatus = {
    roomId,
    name,
    capacity: overrides.capacity ?? 4,
    sequence: overrides.sequence ?? 1000,
    booking: { now: 'Free', currentUntilUtc: null, nextStartUtc: null, unconfirmed: false },
    occupancy: {
      state: 'Vacant',
      unknownReason: null,
      evidenceClass: 'SIMULATED',
      lastUpdatedUtc: '2026-11-27T09:10:30Z',
      receivedAtUtc: '2026-11-27T09:10:30Z',
    },
    noise: overrides.noise === undefined ? noiseOf('Quiet', 35) : overrides.noise,
    energy: overrides.energy ?? null,
  };
  return {
    ...base,
    booking: { ...base.booking, ...overrides.booking },
    occupancy: { ...base.occupancy, ...overrides.occupancy },
  };
}

/** Hub payload: `RoomStatus` + envelope (contract §2). */
export function pushOf(room: RoomStatus, pushedAtUtc = '2026-11-27T09:10:31Z'): RoomStatusChangedMessage {
  return { contractVersion: 1, pushedAtUtc, ...room };
}

/** Atlas has no sensor (US-008-AC6): Unknown / NoSensor, evidence null, no times. */
export const ATLAS = roomStatus('atlas', 'Atlas', {
  capacity: 4,
  occupancy: { state: 'Unknown', unknownReason: 'NoSensor', evidenceClass: null, lastUpdatedUtc: null, receivedAtUtc: null },
  noise: noiseOf('Unknown'),
});

/** The 7 seed rooms at "10:10:30 Vienna" (09:10:30Z), API order = sorted by name. */
export function seedSnapshot(generatedAtUtc = '2026-11-27T09:10:31Z'): RoomStatusSnapshot {
  return {
    generatedAtUtc,
    rooms: [
      ATLAS,
      roomStatus('cygnus', 'Cygnus', { capacity: 10, booking: { nextStartUtc: '2026-11-27T12:00:00Z' } }),
      roomStatus('lyra', 'Lyra', {
        capacity: 12,
        booking: { now: 'Booked', currentUntilUtc: '2026-11-27T10:00:00Z' },
        occupancy: { state: 'Occupied' },
      }),
      roomStatus('nova', 'Nova', { capacity: 2 }),
      roomStatus('orion', 'Orion', {
        capacity: 6,
        booking: { now: 'Booked', currentUntilUtc: '2026-11-27T10:00:00Z' },
      }),
      roomStatus('polaris', 'Polaris', {
        capacity: 8,
        booking: { now: 'Booked', currentUntilUtc: '2026-11-27T10:00:00Z', unconfirmed: true },
        occupancy: {
          state: 'Unknown',
          unknownReason: 'DeviceOffline',
          lastUpdatedUtc: '2026-11-27T09:05:12Z',
          receivedAtUtc: '2026-11-27T09:05:12Z',
        },
      }),
      roomStatus('vega', 'Vega', {
        capacity: 4,
        booking: { now: 'CheckedIn', currentUntilUtc: '2026-11-27T10:00:00Z' },
      }),
    ],
  };
}
