import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { RoomStatusHubMethods } from '../../contracts/signalr-room-status-v1';
import { booking } from '../../testing/booking-fixtures';
import { FakeHub, flushMicrotasks } from '../../testing/fake-hub';
import { pushOf, roomStatus } from '../../testing/room-status-fixtures';
import { DEMO_TIMERS, EMMA, problem, testProviders } from '../../testing/test-helpers';
import { AuthService } from '../auth/auth.service';
import { SESSION_PROBE } from '../http/api.interceptor';
import { TimersService } from '../settings/timers.service';
import { reconnectDelay } from './hub-connection';
import { HubConnectedEvent, LiveHub, PAUSE_AFTER_MS } from './live-hub';

describe('LiveHub (signalr:room-status@v1 client, design §6.4)', () => {
  let hub: LiveHub;
  let fake: FakeHub;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: testProviders() });
    hub = TestBed.inject(LiveHub);
    fake = TestBed.inject(FakeHub);
  });

  afterEach(() => {
    hub.stop();
    vi.useRealTimers();
  });

  async function started(): Promise<void> {
    hub.start();
    await flushMicrotasks();
  }

  it('reconnect policy: 0, 2, 5, 10 s, then 10 s forever (never gives up)', () => {
    expect([0, 1, 2, 3, 4, 50].map(reconnectDelay)).toEqual([0, 2000, 5000, 10000, 10000, 10000]);
  });

  it('start is idempotent; connected$ fires on connect (reconnect=false) and on reconnect (reconnect=true)', async () => {
    const events: HubConnectedEvent[] = [];
    hub.connected$.subscribe((e) => events.push(e));
    await started();
    hub.start();
    await flushMicrotasks();
    expect(fake.connections).toHaveLength(1);
    expect(hub.state()).toBe('connecting');
    await fake.current.completeStart();
    expect(hub.state()).toBe('connected');
    expect(hub.everConnected()).toBe(true);
    fake.current.drop();
    expect(hub.state()).toBe('reconnecting');
    fake.current.reconnect();
    expect(events).toEqual([{ reconnect: false }, { reconnect: true }]);
  });

  it('C4: paused only after 10 s lost (short drops are invisible); cleared on reconnect', async () => {
    await started();
    await fake.current.completeStart();
    fake.current.drop();
    vi.advanceTimersByTime(PAUSE_AFTER_MS - 1);
    expect(hub.paused()).toBe(false);
    fake.current.reconnect();
    vi.advanceTimersByTime(PAUSE_AFTER_MS);
    expect(hub.paused()).toBe(false);

    fake.current.drop();
    vi.advanceTimersByTime(PAUSE_AFTER_MS);
    expect(hub.paused()).toBe(true);
    fake.current.reconnect();
    expect(hub.paused()).toBe(false);
  });

  it('never connected for 10 s ⇒ paused; failed starts retry on the back-off schedule', async () => {
    await started();
    await fake.current.failStart();
    expect(hub.state()).toBe('disconnected');
    await vi.advanceTimersByTimeAsync(0); // first retry immediately
    expect(fake.current.startCalls).toBe(2);
    await fake.current.failStart();
    await vi.advanceTimersByTimeAsync(2_000);
    expect(fake.current.startCalls).toBe(3);
    await fake.current.failStart();
    await vi.advanceTimersByTimeAsync(5_000);
    expect(fake.current.startCalls).toBe(4);
    expect(hub.paused()).toBe(false); // 7 s since start
    await vi.advanceTimersByTimeAsync(3_000);
    expect(hub.paused()).toBe(true);
    await fake.current.completeStart();
    expect(hub.paused()).toBe(false);
    expect(hub.state()).toBe('connected');
  });

  it('onclose restarts the connection loop (reconnect indefinitely)', async () => {
    const events: HubConnectedEvent[] = [];
    hub.connected$.subscribe((e) => events.push(e));
    await started();
    await fake.current.completeStart();
    fake.current.close();
    expect(hub.state()).toBe('disconnected');
    await vi.advanceTimersByTimeAsync(0);
    expect(fake.current.startCalls).toBe(2);
    await fake.current.completeStart();
    expect(events.at(-1)).toEqual({ reconnect: true });
  });

  it('forwards valid messages; ignores malformed payloads and unknown methods (C6); SettingsChanged updates timers', async () => {
    const rooms: unknown[] = [];
    const mine: unknown[] = [];
    hub.roomStatus$.subscribe((r) => rooms.push(r));
    hub.myBooking$.subscribe((m) => mine.push(m));
    await started();
    await fake.current.completeStart();
    const conn = fake.current;
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion')));
    conn.emit(RoomStatusHubMethods.roomStatusChanged, { roomId: 'orion' });
    conn.emit(RoomStatusHubMethods.myBookingChanged, {
      contractVersion: 1,
      reason: 'CheckedIn',
      pushedAtUtc: 'x',
      booking: booking({ bookingId: 'b1', startUtc: '2026-11-27T09:00:00Z', endUtc: '2026-11-27T10:00:00Z' }),
    });
    conn.emit(RoomStatusHubMethods.myBookingChanged, { reason: 'CheckedIn', booking: { bookingId: 1 } });
    conn.emit('SomethingNew', { a: 1 });
    conn.emit(RoomStatusHubMethods.settingsChanged, { ...DEMO_TIMERS, staleThresholdSeconds: 45 });
    expect(rooms).toHaveLength(1);
    expect(mine).toHaveLength(1);
    expect(TestBed.inject(TimersService).staleThresholdSeconds()).toBe(45);
  });

  it('stop (sign-out) stops the connection, clears paused and ignores late events', async () => {
    const rooms: unknown[] = [];
    hub.roomStatus$.subscribe((r) => rooms.push(r));
    await started();
    await fake.current.completeStart();
    const conn = fake.current;
    hub.stop();
    expect(conn.stopCalls).toBe(1);
    expect(hub.state()).toBe('idle');
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion')));
    conn.drop();
    vi.advanceTimersByTime(PAUSE_AFTER_MS);
    expect(rooms).toHaveLength(0);
    expect(hub.paused()).toBe(false);
    expect(hub.state()).toBe('idle');
  });

  describe('F02: session probe after failed (re)connects', () => {
    let http: HttpTestingController;
    let unauthorized: ReturnType<typeof vi.spyOn>;

    beforeEach(() => {
      http = TestBed.inject(HttpTestingController);
      unauthorized = vi.spyOn(TestBed.inject(AuthService), 'handleUnauthorized').mockImplementation(() => undefined);
    });

    afterEach(() => http.verify());

    const probes = (): TestRequest[] => http.match(ApiPaths.me);

    it('2nd failed start → one GET /auth/me through the interceptor; its 401 starts the sign-in flow; once per outage', async () => {
      await started();
      await fake.current.failStart();
      expect(probes()).toHaveLength(0); // a single failure does not probe
      await vi.advanceTimersByTimeAsync(0);
      await fake.current.failStart();
      const [probe, ...more] = probes();
      expect(more).toHaveLength(0);
      expect(probe.request.method).toBe('GET');
      expect(probe.request.context.get(SESSION_PROBE)).toBe(true);
      probe.flush(problem(401, 'auth.required'), { status: 401, statusText: 'Unauthorized' });
      await flushMicrotasks();
      expect(unauthorized).toHaveBeenCalledTimes(1);

      // Further failures in the same outage do not probe again.
      await vi.advanceTimersByTimeAsync(2_000);
      await fake.current.failStart();
      await vi.advanceTimersByTimeAsync(5_000);
      await fake.current.failStart();
      expect(probes()).toHaveLength(0);
    });

    it('a 200 probe changes nothing and reconnecting continues; a new outage may probe again', async () => {
      await started();
      await fake.current.failStart();
      await vi.advanceTimersByTimeAsync(0);
      await fake.current.failStart();
      probes()[0].flush(EMMA);
      await flushMicrotasks();
      expect(unauthorized).not.toHaveBeenCalled();
      await vi.advanceTimersByTimeAsync(2_000);
      expect(fake.current.startCalls).toBe(3);
      await fake.current.completeStart();
      expect(hub.state()).toBe('connected');

      // New outage via automatic reconnect: retry(0) = first attempt (nothing failed yet), retry(1) = 1 failed,
      // retry(2) = 2 failed → probe, retry(3) → no second probe.
      fake.current.drop();
      fake.current.retry(0);
      fake.current.retry(1);
      expect(probes()).toHaveLength(0);
      fake.current.retry(2);
      expect(probes()).toHaveLength(1);
      fake.current.retry(3);
      expect(probes()).toHaveLength(0);
    });

    it('a short drop that reconnects on the first attempt never probes', async () => {
      await started();
      await fake.current.completeStart();
      fake.current.drop();
      fake.current.retry(0);
      fake.current.reconnect();
      expect(hub.state()).toBe('connected');
      expect(probes()).toHaveLength(0);
    });
  });
});
