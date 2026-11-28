import { RoomStatus } from '../../contracts/rest-spacepulse-api-v1';
import { ATLAS, pushOf, roomStatus, seedSnapshot } from '../../testing/room-status-fixtures';
import {
  applyRoom,
  applySnapshot,
  changePhrase,
  changeSummary,
  deriveTile,
  headlineFor,
  RoomMap,
  sortedRooms,
  summaryLine,
  TileContext,
} from './board';

const NOW_MS = Date.parse('2026-11-27T09:10:31Z'); // 10:10:31 Vienna
const LIVE: TileContext = { paused: false, serverNowMs: NOW_MS, staleThresholdSeconds: 30, asOf: new Date(NOW_MS) };

const map = (...rooms: RoomStatus[]): RoomMap => new Map(rooms.map((r) => [r.roomId, r]));
const orion = (sequence: number, now: 'Free' | 'Booked' = 'Free'): RoomStatus =>
  roomStatus('orion', 'Orion', { sequence, booking: { now } });

describe('board reducer (FT-01, contract C1–C3)', () => {
  it('C2: applies a push only with a higher sequence; equal/lower are ignored (order-tolerant, idempotent)', () => {
    const start = map(orion(10));
    const newer = applyRoom(start, orion(11, 'Booked'));
    expect(newer.get('orion')?.booking.now).toBe('Booked');
    expect(applyRoom(newer, orion(11, 'Free'))).toBe(newer); // duplicate
    expect(applyRoom(newer, orion(9, 'Free'))).toBe(newer); // late, older message
  });

  it('C3: replaces the whole room and drops the hub envelope (contractVersion, pushedAtUtc); ignores unknown fields (C6)', () => {
    const payload = { ...pushOf(orion(12, 'Booked')), futureField: 'x' } as RoomStatus;
    const room = applyRoom(new Map(), payload).get('orion') as unknown as Record<string, unknown>;
    expect(room['contractVersion']).toBeUndefined();
    expect(room['pushedAtUtc']).toBeUndefined();
    expect(room['futureField']).toBeUndefined();
    expect((room['booking'] as RoomStatus['booking']).now).toBe('Booked');
  });

  it('C1: snapshot defines the room set; pushes buffered during the request apply only when newer', () => {
    const snapshot = [orion(20), roomStatus('vega', 'Vega', { sequence: 30 })];
    const buffered = [orion(19, 'Booked'), orion(21, 'Booked'), roomStatus('ghost', 'Ghost', { sequence: 99 })];
    const rooms = applySnapshot(map(roomStatus('gone', 'Gone')), snapshot, buffered);
    expect([...rooms.keys()].sort()).toEqual(['orion', 'vega']);
    expect(rooms.get('orion')?.sequence).toBe(21);
    expect(rooms.get('orion')?.booking.now).toBe('Booked');
  });

  it('C1/C2: a state already applied with a higher sequence is not rolled back by an older snapshot item', () => {
    const rooms = applySnapshot(map(orion(50, 'Booked')), [orion(40)], []);
    expect(rooms.get('orion')?.sequence).toBe(50);
  });

  it('ignores malformed snapshot items', () => {
    const rooms = applySnapshot(new Map(), [orion(1), { roomId: 'x' }, null, 'junk'], []);
    expect([...rooms.keys()]).toEqual(['orion']);
  });

  it('fixed positions: sorted by name', () => {
    const rooms = map(roomStatus('vega', 'Vega'), ATLAS, roomStatus('orion', 'Orion'));
    expect(sortedRooms(rooms).map((r) => r.name)).toEqual(['Atlas', 'Orion', 'Vega']);
  });
});

describe('tile derivation (FT-01, board §4–§7, honesty rule)', () => {
  const tiles = () => seedSnapshot().rooms.map((r) => deriveTile(r, LIVE));
  const tile = (id: string) => tiles().find((t) => t.roomId === id)!;

  it('US-009-AC1/AC6/AC7: name, capacity, booking value, occupancy, evidence, updated — no identity fields', () => {
    const cygnus = tile('cygnus');
    expect(cygnus.capacity).toBe('Capacity 10');
    expect(cygnus.headline.label).toBe('Free');
    expect(cygnus.booking).toBe('Free · next 13:00');
    expect(cygnus.occupancy).toBe('Vacant');
    expect(cygnus.evidence).toBe('SIMULATED');
    expect(cygnus.updated).toEqual({ iso: '2026-11-27T09:10:30Z', text: '10:10:30' });
    expect(tile('orion').booking).toBe('Booked until 11:00');
    expect(tile('orion').headline).toMatchObject({ label: 'Booked', icon: 'calendar-clock', kind: 'reserved' });
  });

  it('V-13: three booking values — Free / Booked / Checked-in ("Checked-in" headline with calendar-check)', () => {
    expect(tile('vega').booking).toBe('Checked-in until 11:00');
    expect(tile('vega').headline).toMatchObject({ label: 'Checked-in', icon: 'calendar-check' });
    expect(deriveTile(roomStatus('x', 'X', { booking: { now: 'Teleported' } }), LIVE).booking).toBe('Status unknown');
  });

  it('US-008-AC6 / US-009-AC6: Atlas — Unknown "No sensor", no evidence badge, Updated "—", excluded from coverage', () => {
    const atlas = tile('atlas');
    expect(atlas.headline).toMatchObject({ kind: 'unknown', label: 'Unknown', reason: 'No sensor', icon: 'circle-help' });
    expect(atlas.evidence).toBeNull();
    expect(atlas.updated).toBeNull();
    expect(atlas.occupancy).toBe('Unknown');
    expect(atlas.hasSensor).toBe(false);
  });

  it('US-009-AC3: Unknown reasons (text) — offline with last data, stale, no data yet, SensorUnknown/unrecognised → "No data"', () => {
    expect(tile('polaris').headline.reason).toBe('Sensor offline · last data 10:05:12');
    const stale = roomStatus('s', 'S', { occupancy: { state: 'Unknown', unknownReason: 'Stale' } });
    expect(headlineFor(stale, LIVE).reason).toBe('No data since 10:10:30');
    const staleNoTime = roomStatus('s', 'S', {
      occupancy: { state: 'Unknown', unknownReason: 'Stale', receivedAtUtc: null, lastUpdatedUtc: null },
    });
    expect(headlineFor(staleNoTime, LIVE).reason).toBe('No data yet');
    const sensorUnknown = roomStatus('s', 'S', { occupancy: { state: 'Unknown', unknownReason: 'SensorUnknown' } });
    expect(headlineFor(sensorUnknown, LIVE).reason).toBe('No data');
    const weird = roomStatus('s', 'S', { occupancy: { state: 'Smoky' } });
    expect(headlineFor(weird, LIVE)).toMatchObject({ label: 'Unknown', reason: 'No data' });
  });

  it('honesty rule: Unknown is never Free; Free only for fresh Vacant + booking Free + not paused', () => {
    const free = roomStatus('n', 'Nova');
    expect(headlineFor(free, LIVE).label).toBe('Free');
    expect(headlineFor(free, { ...LIVE, paused: true })).toMatchObject({ label: 'Unknown', reason: 'Live updates paused' });
    // §5.2 client stale rule: 31 s after receipt with threshold 30 s.
    const stale = { ...LIVE, serverNowMs: Date.parse('2026-11-27T09:11:01Z') };
    expect(headlineFor(free, stale)).toMatchObject({ label: 'Unknown', reason: 'No data since 10:10:30' });
    expect(deriveTile(free, stale).occupancy).toBe('Unknown');
    expect(headlineFor(free, { ...LIVE, serverNowMs: Date.parse('2026-11-27T09:11:00Z') }).label).toBe('Free');
    const noTimes = roomStatus('n', 'Nova', { occupancy: { receivedAtUtc: null, lastUpdatedUtc: null } });
    expect(headlineFor(noTimes, LIVE)).toMatchObject({ label: 'Unknown', reason: 'No data' });
    // Booking value stays "Free" (V-13) while the headline is Unknown.
    expect(deriveTile(ATLAS, LIVE).booking).toBe('Free');
  });

  it('Occupied wins over the booking status', () => {
    expect(tile('lyra').headline).toMatchObject({ label: 'Occupied', icon: 'circle-dot', kind: 'occupied' });
  });

  it('V-16: marker only when unconfirmed and booking Booked (never on a free room)', () => {
    expect(tile('polaris').unconfirmed).toBe(true);
    expect(tile('polaris').booking).toBe('Booked until 11:00');
    const inconsistent = roomStatus('o', 'Orion', { booking: { now: 'Free', unconfirmed: true } });
    expect(deriveTile(inconsistent, LIVE).unconfirmed).toBe(false);
  });

  it('paused: values keep their text + " (as of hh:mm:ss)"', () => {
    const paused = deriveTile(roomStatus('n', 'Nova'), { ...LIVE, paused: true, asOf: new Date('2026-11-27T09:12:04Z') });
    expect(paused.booking).toBe('Free (as of 10:12:04)');
    expect(paused.occupancy).toBe('Vacant (as of 10:10:30)');
  });

  it('§7 summary counts by headline (zeros kept) and sensor coverage', () => {
    expect(summaryLine(tiles())).toBe(
      '2 Free · 1 Occupied · 1 Booked · 1 Checked-in · 2 Unknown · 5 of 6 sensors reporting',
    );
  });

  it('§10 announcement phrases: max 3 rooms, then "and n more"; Unknown with reason', () => {
    expect(changePhrase(tile('polaris'))).toBe('Polaris now Unknown, sensor offline');
    expect(changePhrase(tile('cygnus'))).toBe('Cygnus now Free');
    expect(changeSummary(['Orion now Free', 'Lyra now Occupied'])).toBe('Live status: Orion now Free. Lyra now Occupied.');
    expect(changeSummary(['A now Free', 'B now Free', 'C now Free', 'D now Free', 'E now Free'])).toBe(
      'Live status: A now Free. B now Free. C now Free, and 2 more.',
    );
  });
});
