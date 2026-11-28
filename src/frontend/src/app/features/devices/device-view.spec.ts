import { Device } from '../../contracts/rest-spacepulse-api-v1';
import {
  applyOrder,
  compareRows,
  isStale,
  normalizeConnection,
  roomLabel,
  summarize,
  summaryText,
  toRows,
} from './device-view';

describe('device-view', () => {
  const devices: Device[] = [
    { deviceId: 'b', roomId: 'vega', evidenceClass: 'SIMULATED', connection: 'Online' },
    { deviceId: 'a', roomId: 'orion', evidenceClass: 'HW-REMOTE', connection: 'Online' },
    { deviceId: 'c', roomId: 'lyra', evidenceClass: 'SIMULATED', connection: 'Offline' },
  ];
  const names = new Map([
    ['vega', 'Vega'],
    ['orion', 'Orion'],
  ]);

  it('never shows unexpected connection values as Online', () => {
    expect(normalizeConnection('Online')).toBe('Online');
    expect(normalizeConnection('online')).toBe('Unknown');
    expect(normalizeConnection(undefined)).toBe('Unknown');
  });

  it('sorts Offline, Unknown, Online, then by deviceId', () => {
    const rows = toRows(devices, names, false).sort(compareRows);
    expect(rows.map((r) => r.deviceId)).toEqual(['c', 'a', 'b']);
    expect(rows[0].roomName).toBe('Not assigned'); // roomId not in loaded R1 list → "Not assigned"
  });

  it('room label: empty/unknown → "Not assigned"; R1 unavailable → raw roomId', () => {
    expect(roomLabel('vega', names)).toBe('Vega');
    expect(roomLabel('', names)).toBe('Not assigned');
    expect(roomLabel('lyra', names)).toBe('Not assigned');
    expect(roomLabel('lyra', null)).toBe('lyra');
    expect(roomLabel('', null)).toBe('Not assigned');
  });

  it('stale → every row Unknown', () => {
    const rows = toRows(devices, names, true);
    expect(rows.every((r) => r.connection === 'Unknown')).toBe(true);
    expect(summaryText(summarize(rows))).toBe('3 devices · 0 online · 0 offline · 3 unknown');
  });

  it('isStale only after more than 30 s', () => {
    const last = new Date(2026, 0, 1, 12, 0, 0);
    expect(isStale(null, new Date())).toBe(false);
    expect(isStale(last, new Date(last.getTime() + 30_000))).toBe(false);
    expect(isStale(last, new Date(last.getTime() + 30_001))).toBe(true);
  });

  it('applyOrder keeps a frozen order and appends new rows', () => {
    const rows = toRows(devices, names, false);
    expect(applyOrder(rows, ['b', 'a']).map((r) => r.deviceId)).toEqual(['b', 'a', 'c']);
  });

  it('singular summary', () => {
    expect(summaryText({ total: 1, online: 1, offline: 0, unknown: 0 })).toBe(
      '1 device · 1 online · 0 offline · 0 unknown',
    );
  });
});
