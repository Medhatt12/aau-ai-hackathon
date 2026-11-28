import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, RoomStatusSnapshot } from '../../contracts/rest-spacepulse-api-v1';
import { RoomStatusHubMethods } from '../../contracts/signalr-room-status-v1';
import { Announcer } from '../../core/a11y/announcer';
import { LiveHub, PAUSE_AFTER_MS } from '../../core/realtime/live-hub';
import { FakeHub, FakeHubConnection, flushMicrotasks } from '../../testing/fake-hub';
import { pushOf, roomStatus, seedSnapshot } from '../../testing/room-status-fixtures';
import { flushLive, flushTimers, ignoreHealthPings, problem, testProviders } from '../../testing/test-helpers';
import { RESTORED_HIDE_MS } from './live-board-store';
import { ANNOUNCE_INTERVAL_MS, LiveBoardPreferences, LiveStatusPage } from './live-status-page';

const NOW = new Date('2026-11-27T09:10:31Z'); // Fri 27 Nov 10:10:31 Vienna

describe('LiveStatusPage (FT-01, live-status-board v2)', () => {
  let fixture: ComponentFixture<LiveStatusPage>;
  let http: HttpTestingController;
  let hub: LiveHub;
  let el: HTMLElement;
  let announce: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ now: NOW });
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    hub = TestBed.inject(LiveHub);
    announce = vi.spyOn(TestBed.inject(Announcer), 'announce');
  });

  afterEach(() => {
    fixture?.destroy();
    hub.stop();
    ignoreHealthPings(http);
    http.verify({ ignoreCancelled: true });
    vi.useRealTimers();
  });

  async function render(): Promise<void> {
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
  }

  async function open(): Promise<void> {
    fixture = TestBed.createComponent(LiveStatusPage);
    el = fixture.nativeElement as HTMLElement;
    await render();
    flushTimers(http);
  }

  async function flushSnapshot(snapshot: RoomStatusSnapshot = seedSnapshot()): Promise<void> {
    flushLive(http, ApiPaths.roomsStatus, snapshot);
    await render();
  }

  /** Hub connects (C1: connection first, then R4 again). */
  async function connect(): Promise<FakeHubConnection> {
    hub.start();
    await flushMicrotasks();
    const conn = TestBed.inject(FakeHub).current;
    await conn.completeStart();
    await render();
    return conn;
  }

  const announced = (): string[] => announce.mock.calls.map((call: unknown[]) => String(call[0]));
  const text = (selector: string, root: ParentNode = el): string =>
    (root.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const tiles = (): HTMLElement[] => Array.from(el.querySelectorAll<HTMLElement>('[data-testid="room-tile"]'));
  const tile = (roomId: string): HTMLElement => el.querySelector<HTMLElement>(`[data-room="${roomId}"]`)!;
  const headline = (roomId: string): string =>
    `${text('[data-testid="tile-headline"]', tile(roomId))} ${text('[data-testid="tile-reason"]', tile(roomId))}`.trim();

  it('UX-LB-01/02 (US-009-AC1/AC6/AC7): 7 tiles sorted by name with all fields; Atlas without badge; no names', async () => {
    await open();
    await flushSnapshot();

    expect(text('h1')).toBe('Live status');
    expect(text('h2')).toBe('Rooms (7)');
    expect(el.querySelector('ul')?.getAttribute('aria-labelledby')).toBe('rooms-heading');
    expect(tiles().map((t) => text('h3', t))).toEqual(['Atlas', 'Cygnus', 'Lyra', 'Nova', 'Orion', 'Polaris', 'Vega']);
    for (const t of tiles()) {
      expect(t.tagName).toBe('ARTICLE');
      expect(t.getAttribute('aria-labelledby')).toBe(t.querySelector('h3')?.id);
      expect(t.querySelector('button, a, [tabindex]')).toBeNull(); // non-interactive
    }

    const orion = tile('orion');
    expect(text('[data-testid="tile-capacity"]', orion)).toBe('Capacity 6');
    expect(text('[data-testid="evidence-badge"]', orion)).toBe('SIMULATED');
    expect(headline('orion')).toBe('Booked');
    expect(text('[data-testid="tile-booking"]', orion)).toBe('Booked until 11:00');
    expect(text('[data-testid="tile-occupancy"]', orion)).toBe('Vacant');
    expect(orion.querySelector('[data-testid="tile-updated"] time')?.getAttribute('datetime')).toBe('2026-11-27T09:10:30Z');
    expect(text('[data-testid="tile-updated"]', orion)).toBe('10:10:30');

    // Atlas (US-008-AC6): Unknown "No sensor", dashed, no badge, Updated "—" with sr text.
    const atlas = tile('atlas');
    expect(headline('atlas')).toBe('Unknown No sensor');
    expect(atlas.className).toContain('border-dashed');
    expect(atlas.querySelector('[data-testid="evidence-badge"]')).toBeNull();
    expect(text('[data-testid="tile-updated"]', atlas)).toBe('—not available'); // "—" aria-hidden + sr-only text
    expect(el.querySelectorAll('[data-testid="evidence-badge"]')).toHaveLength(6);

    // V-13 texts, V-16 marker.
    expect(headline('vega')).toBe('Checked-in');
    expect(text('[data-testid="tile-booking"]', tile('vega'))).toBe('Checked-in until 11:00');
    expect(text('[data-testid="tile-flag"]', tile('polaris'))).toBe('Unconfirmed — sensor unknown');
    expect(headline('polaris')).toBe('Unknown Sensor offline · last data 10:05:12');
    expect(el.querySelectorAll('[data-testid="tile-flag"]')).toHaveLength(1);
    expect(headline('cygnus')).toBe('Free');
    expect(text('[data-testid="tile-booking"]', tile('cygnus'))).toBe('Free · next 13:00');

    expect(text('[data-testid="live-summary"]')).toBe(
      '2 Free · 1 Occupied · 1 Booked · 1 Checked-in · 2 Unknown · 5 of 6 sensors reporting',
    );
    expect(text('[data-testid="live-status-line"]')).toBe('Connecting to live updates…');
    for (const forbidden of ['Emma', 'Ben', 'Sprint', 'bookingId', 'userId']) expect(el.textContent).not.toContain(forbidden);
  });

  it('UX-LB-03 (US-009-AC3): Unknown is text + icon + dashed border, never green; Free is solid', async () => {
    await open();
    await flushSnapshot();
    const badge = tile('polaris').querySelector('[data-testid="tile-headline"]')!;
    expect(badge.className).toContain('border-dashed');
    expect(badge.className).not.toContain('status-free');
    expect(badge.querySelector('app-icon')).not.toBeNull();
    expect(text('[data-testid="tile-occupancy"]', tile('polaris'))).toBe('Unknown');
    expect(tile('cygnus').querySelector('[data-testid="tile-headline"]')?.className).toContain('text-status-free');
    expect(tile('cygnus').className).toContain('border-solid');
  });

  it('C1/C2: connection first, then R4; pushes during the request are buffered and applied only when newer', async () => {
    await open();
    const conn = await connect(); // R4 repeated after connect (switchMap supersedes the first)
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001, occupancy: { state: 'Occupied' } })));
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('nova', 'Nova', { sequence: 999, occupancy: { state: 'Occupied' } })));
    await render();
    expect(tiles()).toHaveLength(0); // nothing rendered before the snapshot
    await flushSnapshot();
    expect(headline('orion')).toBe('Occupied'); // newer buffered push applied
    expect(headline('nova')).toBe('Free'); // older buffered push dropped
    expect(text('[data-testid="live-status-line"]')).toBe('Live · data as of 10:10:31');
  });

  it('US-009-AC2/AC4: pushes replace the room (auto-release → Free), ≤ 1 visual update per tile per second, old sequences ignored', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    expect(headline('orion')).toBe('Booked');

    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001 })));
    await render();
    expect(headline('orion')).toBe('Free'); // released: Free within the push, no reload
    expect(text('[data-testid="tile-booking"]', tile('orion'))).toBe('Free');

    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1002, occupancy: { state: 'Occupied' } })));
    await render();
    expect(headline('orion')).toBe('Free'); // throttled
    await vi.advanceTimersByTimeAsync(1_000);
    await render();
    expect(headline('orion')).toBe('Occupied'); // latest wins within 1 s

    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001 })));
    await vi.advanceTimersByTimeAsync(2_000);
    await render();
    expect(headline('orion')).toBe('Occupied'); // C2
  });

  it('US-009-AC5 / UX-LB-06: paused after ≥ 10 s, every tile Unknown + "(as of …)"; restored only after R4; announced once each', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    conn.drop();
    await vi.advanceTimersByTimeAsync(PAUSE_AFTER_MS - 1_000);
    await render();
    expect(el.querySelector('[data-testid="live-banner"]')).toBeNull(); // short drop: no flicker
    expect(headline('cygnus')).toBe('Free');

    await vi.advanceTimersByTimeAsync(1_000);
    await render();
    expect(text('[data-testid="live-banner"]')).toBe('Live updates paused. Reconnecting… Showing data as of 10:10:31.');
    expect(el.querySelector('[data-testid="live-banner"]')?.getAttribute('role')).toBeNull();
    expect(text('[data-testid="live-status-line"]')).toBe('Live updates paused · data as of 10:10:31');
    expect(tiles().every((t) => t.getAttribute('data-headline') === 'unknown')).toBe(true);
    expect(headline('cygnus')).toBe('Unknown Live updates paused');
    expect(text('[data-testid="tile-booking"]', tile('cygnus'))).toBe('Free · next 13:00 (as of 10:10:31)');
    expect(text('[data-testid="tile-occupancy"]', tile('cygnus'))).toBe('Vacant (as of 10:10:30)');
    expect(text('[data-testid="live-summary"]')).toBe('Live updates paused — counts as of 10:10:31');
    expect(el.querySelector('[data-testid="room-tile"] .text-status-free')).toBeNull(); // no green while paused
    expect(announced().filter((m) => m === 'Live updates paused.')).toHaveLength(1);

    conn.reconnect(); // Restoring: still paused until R4 returns
    await render();
    expect(headline('cygnus')).toBe('Unknown Live updates paused');
    await vi.advanceTimersByTimeAsync(5_000);
    const later = seedSnapshot('2026-11-27T09:10:46Z');
    flushLive(http, ApiPaths.roomsStatus, later);
    await render();
    expect(headline('cygnus')).toBe('Free');
    expect(text('[data-testid="live-banner"]')).toBe('Live updates restored.');
    expect(announce).toHaveBeenCalledWith('Live updates restored.');
    await vi.advanceTimersByTimeAsync(RESTORED_HIDE_MS);
    await render();
    expect(el.querySelector('[data-testid="live-banner"]')).toBeNull();
    expect(announced().filter((m) => m === 'Live updates paused.')).toHaveLength(1);
  });

  it('resync failure after reconnect: stays paused with "Couldn\'t refresh live status." + Try again (re-runs R4)', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    conn.drop();
    await vi.advanceTimersByTimeAsync(PAUSE_AFTER_MS);
    conn.reconnect();
    await render();
    http.expectOne(ApiPaths.roomsStatus).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="page-alert-message"]')).toBe("Couldn't refresh live status. Showing data as of 10:10:31.");
    expect(el.querySelector('[data-testid="page-alert"] [role="alert"]')).toBeNull();
    expect(headline('cygnus')).toBe('Unknown Live updates paused');
    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await flushSnapshot();
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
    expect(headline('cygnus')).toBe('Free');
    expect(text('[data-testid="live-banner"]')).toBe('Live updates restored.');
  });

  it('UX-LB-07 (US-008-AC2): client stale rule while connected — no data for > 30 s ⇒ Unknown "No data since …"', async () => {
    await open();
    await connect();
    await flushSnapshot();
    await vi.advanceTimersByTimeAsync(25_000); // 10:10:56 — 26 s after receipt
    await render();
    expect(headline('nova')).toBe('Free');
    await vi.advanceTimersByTimeAsync(5_000); // 31 s
    await render();
    expect(headline('nova')).toBe('Unknown No data since 10:10:30');
    expect(text('[data-testid="tile-occupancy"]', tile('nova'))).toBe('Unknown');
  });

  it('UX-LB-09: loading skeletons (aria-busy, no "Free"); load error → alert + Try again; empty → "No rooms configured yet."', async () => {
    await open();
    await vi.advanceTimersByTimeAsync(300);
    await render();
    expect(el.querySelector('ul[aria-busy="true"]')).not.toBeNull();
    expect(el.querySelectorAll('li[aria-hidden="true"]')).toHaveLength(7);
    expect(text('.sr-only')).toBe('Loading live status…');
    expect(el.textContent).not.toContain('Free');

    http.expectOne(ApiPaths.roomsStatus).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="page-alert-message"]')).toBe("Live status couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(tiles()).toHaveLength(0);
    expect(el.querySelector('[data-testid="live-summary"]')).toBeNull();

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    http.expectOne(ApiPaths.roomsStatus).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(el.querySelector('[role="alert"]')?.textContent?.trim()).toBe("Live status couldn't be loaded.");

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await flushSnapshot({ generatedAtUtc: NOW.toISOString(), rooms: [] });
    expect(text('[data-testid="live-empty"]')).toBe('No rooms configured yet.');
    expect(el.querySelector('[data-testid="live-status-line"]')).not.toBeNull();
  });

  it('UX-LB-08: "Announce changes" off by default; on → at most one summary per 30 s, data changes only', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    const toggle = el.querySelector<HTMLButtonElement>('[data-testid="announce-toggle"]')!;
    expect(toggle.getAttribute('aria-pressed')).toBe('false');
    expect(toggle.textContent?.trim()).toBe('Announce changes');

    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001 })));
    await render();
    expect(announced().some((m) => m.startsWith('Live status:'))).toBe(false);

    toggle.click();
    await render();
    expect(toggle.getAttribute('aria-pressed')).toBe('true');
    expect(TestBed.inject(LiveBoardPreferences).announceChanges()).toBe(true);
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('lyra', 'Lyra', { sequence: 1001 })));
    await render();
    expect(announce).toHaveBeenLastCalledWith('Live status: Lyra now Free.');

    await vi.advanceTimersByTimeAsync(2_000);
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('nova', 'Nova', { sequence: 1001, occupancy: { state: 'Occupied' } })));
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('vega', 'Vega', { sequence: 1001, occupancy: { state: 'Unknown', unknownReason: 'DeviceOffline' } })));
    await render();
    expect(announce).toHaveBeenLastCalledWith('Live status: Lyra now Free.'); // throttled
    await vi.advanceTimersByTimeAsync(ANNOUNCE_INTERVAL_MS);
    await render();
    expect(announce).toHaveBeenLastCalledWith(
      'Live status: Nova now Occupied. Vega now Unknown, sensor offline.',
    );
  });

  it('UX-LB-04: headline change → one-shot highlight; with reduced motion a static "Changed hh:mm:ss" for 10 s', async () => {
    const original = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: query.includes('reduce'),
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    })) as unknown as typeof window.matchMedia;
    try {
      await open();
    } finally {
      window.matchMedia = original;
    }
    const conn = await connect();
    await flushSnapshot();
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001 })));
    await render();
    expect(text('[data-testid="tile-changed"]', tile('orion'))).toBe('Changed 10:10:31');
    expect(tile('orion').querySelector('.sp-status-changed')).toBeNull();
    await vi.advanceTimersByTimeAsync(10_000);
    await render();
    expect(tile('orion').querySelector('[data-testid="tile-changed"]')).toBeNull();
  });

  it('UX-LB-04: without reduced motion the highlight layer is rendered (aria-hidden) and no "Changed" text', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    conn.emit(RoomStatusHubMethods.roomStatusChanged, pushOf(roomStatus('orion', 'Orion', { sequence: 1001 })));
    await render();
    const layer = tile('orion').querySelector('.sp-status-changed');
    expect(layer?.getAttribute('aria-hidden')).toBe('true');
    expect(tile('orion').querySelector('[data-testid="tile-changed"]')).toBeNull();
  });

  it('US-034: noise chip per tile as text (sr text spelled out); hub push updates it; Unknown dashed, never Quiet', async () => {
    await open();
    const conn = await connect();
    await flushSnapshot();
    const noise = (roomId: string): Element => tile(roomId).querySelector('[data-testid="tile-noise"]')!;
    expect(text('[data-testid="tile-noise-text"]', tile('orion')))    .toBe('Quiet · 35.0 dB(A) · relative level');
        expect(text('.sr-only', noise('orion'))).toBe('Quiet, 35.0 decibels A-weighted, relative level');
    expect(noise('atlas').getAttribute('data-noise')).toBe('Unknown');
    expect(noise('atlas').querySelector('span')?.className).toContain('border-dashed');
    expect(text('[data-testid="evidence-badge"]', tile('orion'))).toBe('SIMULATED'); // labelling unchanged

    conn.emit(
      RoomStatusHubMethods.roomStatusChanged,
      pushOf(roomStatus('orion', 'Orion', { sequence: 1001, noise: { level: 'Noisy', levelDbA: 71.2, calibrated: false, receivedAtUtc: '2026-11-27T09:10:31Z' } })),
    );
    await render();
    expect(text('[data-testid="tile-noise-text"]', tile('orion'))).toBe('Noisy · 71.2 dB(A) · relative level');

    await vi.advanceTimersByTimeAsync(1_000);
    conn.emit(
      RoomStatusHubMethods.roomStatusChanged,
      pushOf(roomStatus('orion', 'Orion', { sequence: 1002, noise: { level: 'Unknown', levelDbA: null, calibrated: null, receivedAtUtc: '2026-11-27T09:10:31Z' } })),
    );
    await vi.advanceTimersByTimeAsync(1_000);
    await render();
    expect(noise('orion').getAttribute('data-noise')).toBe('Unknown');
    expect(text('[data-testid="tile-noise-text"]', tile('orion'))).toBe('Unknown');
  });
});
