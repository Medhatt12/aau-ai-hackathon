import { EcoTimers, RoomEnergy, SustainabilityRoom, SustainabilityToday } from '../contracts/rest-spacepulse-api-v1';

/** E2 demo stack (rest-api-v1 §2 example): D = M = 60 s, overridden. */
export const DEMO_ECO_TIMERS: EcoTimers = {
  ecoVacantDelaySeconds: 60,
  ecoMinIntervalSeconds: 60,
  ecoLookaheadSeconds: 900,
  overrides: ['ecoVacantDelaySeconds', 'ecoMinIntervalSeconds'],
};

/** E2 production defaults (600 / 300 / 900), no overrides. */
export const DEFAULT_ECO_TIMERS: EcoTimers = {
  ecoVacantDelaySeconds: 600,
  ecoMinIntervalSeconds: 300,
  ecoLookaheadSeconds: 900,
  overrides: [],
};

/** Contract-shaped `RoomEnergy` (nulls always emitted). Default: Eco, Confirmed, VacantNoBookingSoon, SIMULATED. */
export function energyOf(overrides: Partial<RoomEnergy> = {}): RoomEnergy {
  return {
    mode: 'Eco',
    state: 'Confirmed',
    unconfirmedReason: null,
    reason: 'VacantNoBookingSoon',
    nextBookingStartUtc: null,
    decidedAtUtc: '2026-11-27T09:09:00Z',
    confirmedAtUtc: '2026-11-27T09:09:01Z',
    evidenceClass: 'SIMULATED',
    ...overrides,
  };
}

function room(
  roomId: string,
  name: string,
  ecoHours: number,
  energy: RoomEnergy | null,
  powerDeltaKw = 0.5,
): SustainabilityRoom {
  return { roomId, name, powerDeltaKw, ecoHours, estimatedKwh: ecoHours * powerDeltaKw, evidenceClass: 'SIMULATED', energy };
}

/** US-023-AC3 fixture (as of 12:00 Vienna): 2.50 h, 1.25 kWh, 0.25 kg CO2e; AC4: 2.25 h recovered, 3 releases. */
export function ac3Sustainability(overrides: Partial<SustainabilityToday> = {}): SustainabilityToday {
  return {
    asOfUtc: '2026-11-28T11:00:00.123Z',
    periodStartUtc: '2026-11-27T23:00:00Z',
    timeZone: 'Europe/Vienna',
    ecoHours: 2.5,
    estimatedKwh: 1.25,
    estimatedCo2eKg: 0.25,
    powerDeltaKw: 0.5,
    emissionFactorKgPerKwh: 0.2,
    evidenceClasses: ['SIMULATED'],
    roomHoursRecovered: { hours: 2.25, releasedBookings: 3, autoReleased: 2, releasedEarly: 1 },
    rooms: [
      room('cygnus', 'Cygnus', 0.5, energyOf()),
      room('lyra', 'Lyra', 1.0, energyOf({ mode: 'Comfort', reason: 'Occupied' })),
      room('nova', 'Nova', 0.5, energyOf({ mode: 'Comfort', state: 'Pending', confirmedAtUtc: null })),
      room('orion', 'Orion', 0.5, energyOf({ mode: 'Comfort', reason: 'Occupied' })),
      room(
        'polaris',
        'Polaris',
        0,
        energyOf({ mode: 'Comfort', state: 'Unconfirmed', unconfirmedReason: 'DeviceOffline', reason: 'SensorUnknown', confirmedAtUtc: null }),
      ),
      room(
        'vega',
        'Vega',
        0,
        energyOf({ state: 'Unconfirmed', unconfirmedReason: 'NoAcknowledgement', confirmedAtUtc: null }),
      ),
    ],
    ecoTimers: DEMO_ECO_TIMERS,
    ...overrides,
  };
}

/** US-023-AC2 fixture: 10.00 confirmed Eco hours over 6 rooms with the given power delta (0.5 → 5.00 kWh). */
export function ac2Sustainability(powerDeltaKw = 0.5): SustainabilityToday {
  const base = ac3Sustainability();
  const hours = [2, 2, 1.5, 1.5, 1.5, 1.5];
  const rooms = base.rooms.map((r, i) => room(r.roomId, r.name, hours[i], r.energy, powerDeltaKw));
  const kwh = rooms.reduce((sum, r) => sum + r.estimatedKwh, 0);
  return {
    ...base,
    ecoHours: 10.0,
    estimatedKwh: kwh,
    estimatedCo2eKg: kwh * 0.2,
    powerDeltaKw,
    rooms,
  };
}

/** US-023-AC7 fixture: fresh stack start — all zeros, rooms listed with 0 values. */
export function emptySustainability(): SustainabilityToday {
  const base = ac3Sustainability();
  return {
    ...base,
    ecoHours: 0,
    estimatedKwh: 0,
    estimatedCo2eKg: 0,
    roomHoursRecovered: { hours: 0, releasedBookings: 0, autoReleased: 0, releasedEarly: 0 },
    rooms: base.rooms.map((r) => ({ ...r, ecoHours: 0, estimatedKwh: 0, energy: energyOf({ mode: 'Comfort', state: 'Pending', confirmedAtUtc: null }) })),
  };
}
