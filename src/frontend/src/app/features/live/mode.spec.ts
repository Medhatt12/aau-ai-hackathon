import { energyOf } from '../../testing/eco-fixtures';
import { ATLAS, roomStatus } from '../../testing/room-status-fixtures';
import { deriveTile, modePhrase, TileContext } from './board';
import { deriveMode, ModeContext } from './mode';

const DEVICE: ModeContext = { hasDevice: true, ecoVacantDelaySeconds: 60, fallbackEvidence: 'SIMULATED' };
const NOW_MS = Date.parse('2026-11-27T09:10:31Z');
const LIVE: TileContext = {
  paused: false,
  serverNowMs: NOW_MS,
  staleThresholdSeconds: 30,
  asOf: new Date(NOW_MS),
  ecoVacantDelaySeconds: 60,
};

describe('deriveMode (FT-01, eco-mode spec §3.1 — UX-ES-04)', () => {
  it.each([
    ['Eco', 'Pending', null, 'Eco (pending)', 'leaf', true, false],
    ['Comfort', 'Pending', null, 'Comfort (pending)', 'thermometer', true, false],
    ['Eco', 'Confirmed', null, 'Eco (confirmed)', 'leaf', false, false],
    ['Comfort', 'Confirmed', null, 'Comfort (confirmed)', 'thermometer', false, false],
    ['Eco', 'ConfirmedLate', 'NoAcknowledgement', 'Eco (confirmed late)', 'leaf', false, false],
    ['Comfort', 'ConfirmedLate', 'DeviceOffline', 'Comfort (confirmed late)', 'thermometer', false, false],
    ['Eco', 'Unconfirmed', 'NoAcknowledgement', 'Eco — Unconfirmed (no acknowledgement)', 'circle-alert', false, true],
    ['Comfort', 'Unconfirmed', 'DeviceOffline', 'Comfort — Unconfirmed (device offline)', 'circle-alert', false, true],
    ['Eco', 'Unconfirmed', 'Rejected', 'Eco — Unconfirmed (rejected)', 'circle-alert', false, true],
    ['Comfort', 'Unconfirmed', 'Failed', 'Comfort — Unconfirmed (failed)', 'circle-alert', false, true],
    ['Eco', 'Unconfirmed', 'Expired', 'Eco — Unconfirmed (expired)', 'circle-alert', false, true],
    ['Comfort', 'Unconfirmed', 'SomethingNew', 'Comfort — Unconfirmed', 'circle-alert', false, true],
    ['Eco', 'Unconfirmed', null, 'Eco — Unconfirmed', 'circle-alert', false, true],
  ] as const)('%s / %s / %s → "%s"', (mode, state, unconfirmedReason, text, icon, muted, warning) => {
    const view = deriveMode(energyOf({ mode, state, unconfirmedReason }), DEVICE);
    expect(view.kind).toBe('known');
    expect(view.text).toBe(text);
    expect(view.icon).toBe(icon);
    expect(view.muted).toBe(muted);
    expect(view.warning).toBe(warning);
    expect(view.evidence).toBe('SIMULATED');
  });

  it('missing / unrecognised data ⇒ "Mode unknown" (never a default Eco/Comfort); Atlas (no device, null) ⇒ "—"', () => {
    for (const energy of [
      null,
      undefined,
      'Eco',
      energyOf({ mode: 'Turbo' }),
      energyOf({ state: 'Superseded' }),
      { mode: 'Eco' },
    ]) {
      const view = deriveMode(energy, DEVICE);
      expect(view.kind).toBe('unknown');
      expect(view.text).toBe('Mode unknown');
      expect(view.icon).toBe('circle-help');
      expect(view.evidence).toBeNull();
      expect(view.reason).toBeNull();
      expect(view.finalPhrase).toBeNull();
    }
    const atlas = deriveMode(null, { hasDevice: false, ecoVacantDelaySeconds: 60, fallbackEvidence: null });
    expect(atlas.kind).toBe('none');
    expect(atlas.text).toBe('—');
    expect(atlas.icon).toBeNull();
    expect(atlas.evidence).toBeNull();
  });

  it('evidence: indicator class from the payload, fallback to the room class, never upgraded', () => {
    expect(deriveMode(energyOf({ evidenceClass: 'HW-REMOTE' }), DEVICE).evidence).toBe('HW-REMOTE');
    const missing = { ...energyOf(), evidenceClass: undefined } as unknown;
    expect(deriveMode(missing, DEVICE).evidence).toBe('SIMULATED');
  });

  it('reason line (AC10, §3.3) with D formatted by §3.4; missing inputs ⇒ no line', () => {
    const reason = (overrides: Parameters<typeof energyOf>[0], ctx: ModeContext = DEVICE) =>
      deriveMode(energyOf(overrides), ctx).reason;
    expect(reason({ reason: 'VacantNoBookingSoon' })).toBe('Reason: Vacant ≥ 1 min, no booking soon');
    expect(reason({ reason: 'VacantNoBookingSoon' }, { ...DEVICE, ecoVacantDelaySeconds: 600 })).toBe(
      'Reason: Vacant ≥ 10 min, no booking soon',
    );
    expect(reason({ reason: 'VacantNoBookingSoon' }, { ...DEVICE, ecoVacantDelaySeconds: null })).toBeNull();
    expect(reason({ mode: 'Comfort', reason: 'VacantWaiting' })).toBe('Reason: Vacant — Eco after 1 min vacant');
    expect(reason({ mode: 'Comfort', reason: 'Occupied' })).toBe('Reason: Occupied');
    expect(reason({ mode: 'Comfort', reason: 'BookedNow' })).toBe('Reason: Booked now');
    expect(reason({ mode: 'Comfort', reason: 'BookingSoon', nextBookingStartUtc: '2026-11-27T13:00:00Z' })).toBe(
      'Reason: Booking at 14:00',
    );
    expect(reason({ mode: 'Comfort', reason: 'BookingSoon', nextBookingStartUtc: null })).toBeNull();
    expect(reason({ mode: 'Comfort', reason: 'SensorUnknown' })).toBe('Reason: Sensor unknown (fail-safe)');
    expect(reason({ reason: 'Resync' })).toBeNull();
  });

  it('paused: last text + " (as of hh:mm:ss)", reason hidden, icon unchanged', () => {
    const view = deriveMode(energyOf(), { ...DEVICE, paused: true, pausedAsOf: new Date('2026-11-27T09:12:04Z') });
    expect(view.text).toBe('Eco (confirmed) (as of 10:12:04)');
    expect(view.reason).toBeNull();
    expect(view.icon).toBe('leaf');
  });
});

describe('deriveTile mode + modePhrase (eco-mode spec §2/§5)', () => {
  it('device room with null energy ⇒ "Mode unknown"; Atlas ⇒ "—"', () => {
    expect(deriveTile(roomStatus('orion', 'Orion'), LIVE).mode.text).toBe('Mode unknown');
    expect(deriveTile(ATLAS, LIVE).mode.kind).toBe('none');
  });

  it('announcement phrases only for final states', () => {
    const tile = (energy: ReturnType<typeof energyOf>, name = 'Orion') =>
      deriveTile(roomStatus(name.toLowerCase(), name, { energy }), LIVE);
    expect(modePhrase(tile(energyOf()))).toBe('Orion mode now Eco, confirmed');
    expect(
      modePhrase(tile(energyOf({ mode: 'Comfort', state: 'Unconfirmed', unconfirmedReason: 'DeviceOffline' }), 'Polaris')),
    ).toBe('Polaris mode now Comfort, unconfirmed, device offline');
    expect(modePhrase(tile(energyOf({ mode: 'Comfort', state: 'ConfirmedLate' }), 'Vega'))).toBe(
      'Vega mode now Comfort, confirmed late',
    );
    expect(modePhrase(tile(energyOf({ state: 'Pending' })))).toBeNull();
  });
});
