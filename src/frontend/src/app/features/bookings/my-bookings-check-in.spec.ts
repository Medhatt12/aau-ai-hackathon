import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, Booking } from '../../contracts/rest-spacepulse-api-v1';
import { RoomStatusHubMethods } from '../../contracts/signalr-room-status-v1';
import { Announcer } from '../../core/a11y/announcer';
import { LiveHub, PAUSE_AFTER_MS } from '../../core/realtime/live-hub';
import { booking, SEED_ROOMS } from '../../testing/booking-fixtures';
import { FakeHub, FakeHubConnection, flushMicrotasks } from '../../testing/fake-hub';
import { flushLive, flushTimers, ignoreHealthPings, problem, testProviders } from '../../testing/test-helpers';
import { MyBookingsPage, NOTICE_RESTORED_HIDE_MS, PUSH_ANNOUNCE_INTERVAL_MS, SAFETY_REFETCH_MS } from './my-bookings-page';

const NOW = new Date('2026-11-28T09:05:30Z'); // Sat 28 Nov 10:05:30 Vienna — demo stack, grace 1 min

/** Demo beat: Orion 10:00–11:00 booked at 10:05 ⇒ window 10:05–10:06 (US-011-AC6), state C. */
const ORION = booking({
  bookingId: 'b-orion',
  roomId: 'orion',
  startUtc: '2026-11-28T09:00:00Z',
  endUtc: '2026-11-28T10:00:00Z',
  attendees: 3,
  createdAtUtc: '2026-11-28T09:05:00Z',
  checkInWindow: { opensAtUtc: '2026-11-28T09:05:00Z', graceExpiresAtUtc: '2026-11-28T09:06:00Z' },
});
/** Polaris evaluated Unverified at grace expiry (state E). */
const POLARIS = booking({
  bookingId: 'b-polaris',
  roomId: 'polaris',
  startUtc: '2026-11-28T09:00:00Z',
  endUtc: '2026-11-28T10:00:00Z',
  flags: ['UnconfirmedSensorUnknown'],
  ghost: { classification: 'Unverified', evaluatedAtUtc: '2026-11-28T09:04:05Z' },
  checkInWindow: { opensAtUtc: '2026-11-28T09:03:00Z', graceExpiresAtUtc: '2026-11-28T09:04:00Z' },
});
/** Nova 10:15–11:15: window opens in 20 s (state A → B without reload). */
const NOVA = booking({
  bookingId: 'b-nova',
  roomId: 'nova',
  startUtc: '2026-11-28T09:15:00Z',
  endUtc: '2026-11-28T10:15:00Z',
  attendees: 2,
  checkInWindow: { opensAtUtc: '2026-11-28T09:05:50Z', graceExpiresAtUtc: '2026-11-28T09:16:00Z' },
});

describe('MyBookingsPage — ITER-02 check-in and ghost states (FT-02, my-bookings v3 §10)', () => {
  let fixture: ComponentFixture<MyBookingsPage>;
  let http: HttpTestingController;
  let el: HTMLElement;
  let announce: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ now: NOW });
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    announce = vi.spyOn(TestBed.inject(Announcer), 'announce');
  });

  afterEach(() => {
    fixture?.destroy();
    TestBed.inject(LiveHub).stop();
    ignoreHealthPings(http);
    http.verify({ ignoreCancelled: true });
    vi.useRealTimers();
  });

  async function render(): Promise<void> {
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
  }

  async function open(list: Booking[], timers = true): Promise<void> {
    fixture = TestBed.createComponent(MyBookingsPage);
    el = fixture.nativeElement as HTMLElement;
    await render();
    if (timers) flushTimers(http);
    else http.expectOne(ApiPaths.settingsTimers).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    mine().flush(list);
    flushLive(http, ApiPaths.rooms, SEED_ROOMS);
    await render();
  }

  function mine(): TestRequest {
    const live = http.match((r) => r.url === ApiPaths.bookingsMine).filter((r) => !r.cancelled);
    if (live.length !== 1) throw new Error(`expected one B2 request, found ${live.length}`);
    return live[0];
  }

  async function connectHub(): Promise<FakeHubConnection> {
    TestBed.inject(LiveHub).start();
    await flushMicrotasks();
    const conn = TestBed.inject(FakeHub).current;
    await conn.completeStart();
    await render();
    mine().flush([...currentList()]); // re-fetch after (re)connect (§10.5)
    await render();
    return conn;
  }

  let lastList: Booking[] = [];
  const currentList = (): Booking[] => lastList;

  const text = (selector: string, root: ParentNode = el): string =>
    (root.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const card = (id: string): HTMLElement => el.querySelector<HTMLElement>(`[data-booking-card="${id}"]`)!;
  const checkInButton = (id: string): HTMLButtonElement | null =>
    el.querySelector<HTMLButtonElement>(`[data-check-in="${id}"]`);
  const status = (id: string): HTMLElement => el.querySelector<HTMLElement>(`[data-booking-status="${id}"]`)!;

  async function openDemo(timers = true): Promise<void> {
    lastList = [ORION, POLARIS, NOVA];
    await open(lastList, timers);
  }

  it('UX-MB-08 / UX-MB-12 (US-011-AC3/AC7, V-16): state C with demo grace label; state E without check-in', async () => {
    await openDemo();
    const orion = card('b-orion');
    expect(orion.getAttribute('data-state')).toBe('C');
    expect(text('[data-testid="booking-status"]', orion)).toBe('Confirmed');
    expect(text('[data-testid="checkin-helper"]', orion)).toBe('Check in by 10:06, or the room may be released for others.');
    expect(text('[data-testid="checkin-window"]', orion)).toBe('Check-in window: 10:05–10:06 · Grace: 1 min (demo setting)');
    expect(text(`[data-check-in="b-orion"]`)).toBe('Check in, Orion, Sat 28 Nov 10:00–11:00');
    expect(orion.querySelector('[data-cancel-booking]')).toBeNull();
    expect(orion.querySelector('[data-testid="started-helper"]')).toBeNull();
    expect(orion.querySelector('[data-testid="checkin-helper"] app-icon')).not.toBeNull();

    const polaris = card('b-polaris');
    expect(polaris.getAttribute('data-state')).toBe('E');
    expect(text('[data-testid="booking-status"]', polaris)).toBe('Unconfirmed — sensor unknown');
    expect(text('[data-testid="unconfirmed-explanation"]', polaris)).toBe(
      "We couldn't confirm whether Polaris is in use, so it wasn't released. Your booking stays active until 11:00.",
    );
    expect(polaris.querySelector('button')).toBeNull();
    expect(polaris.textContent).not.toMatch(/Check in by|is free|was released/);

    const nova = card('b-nova');
    expect(nova.getAttribute('data-state')).toBe('A');
    expect(nova.querySelector('[data-cancel-booking]')).not.toBeNull();
    expect(checkInButton('b-nova')).toBeNull();
  });

  it('S1 failure: window line without the grace part (silent)', async () => {
    await openDemo(false);
    expect(text('[data-testid="checkin-window"]', card('b-orion'))).toBe('Check-in window: 10:05–10:06');
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
  });

  it('UX-MB-09 (US-012-AC1/AC5): Check in → "Checking in…" → Checked in; focus on status line; announced', async () => {
    await openDemo();
    const button = checkInButton('b-orion')!;
    button.focus();
    button.click();
    await render();
    const post = http.expectOne(ApiPaths.checkIn('b-orion'));
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({});
    expect(post.request.headers.get('Content-Type')).toBe('application/json');
    expect(checkInButton('b-orion')?.getAttribute('aria-busy')).toBe('true');
    expect(text('[data-check-in="b-orion"]')).toContain('Checking in…');
    checkInButton('b-orion')!.click(); // ignored while pending
    http.expectNone(ApiPaths.checkIn('b-orion'));

    post.flush({ ...ORION, status: 'CheckedIn', checkIn: { atUtc: '2026-11-28T09:05:31Z', method: 'Manual' } });
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Checked in');
    expect(text('[data-testid="checked-in-at"]', card('b-orion'))).toBe('Checked in at 10:05.');
    expect(checkInButton('b-orion')).toBeNull();
    expect(document.activeElement).toBe(status('b-orion'));
    expect(announce).toHaveBeenCalledWith('Checked in to Orion.');
  });

  it('UX-MB-10: Check in appears exactly at opensAt without reload; 409 check-in-not-open shows the server detail as an alert', async () => {
    await openDemo();
    expect(checkInButton('b-nova')).toBeNull();
    await vi.advanceTimersByTimeAsync(20_000); // 10:05:50 = opensAt (boundary timer, not the 30 s tick)
    await render();
    expect(card('b-nova').getAttribute('data-state')).toBe('B');
    const button = checkInButton('b-nova')!;
    expect(card('b-nova').querySelector('[data-cancel-booking]')).not.toBeNull(); // before start: both, Check in first
    expect(button.compareDocumentPosition(card('b-nova').querySelector('[data-cancel-booking]')!)).toBe(
      Node.DOCUMENT_POSITION_FOLLOWING,
    );
    button.focus();
    button.click();
    await render();
    http
      .expectOne(ApiPaths.checkIn('b-nova'))
      .flush(problem(409, 'booking.check-in-not-open', 'Check-in opens at 10:05'), { status: 409, statusText: 'Conflict' });
    await render();
    const alert = card('b-nova').querySelector('[data-testid="card-error"]');
    expect(alert?.getAttribute('role')).toBe('alert');
    expect(alert?.textContent?.trim()).toBe('Check-in opens at 10:05');
    expect(document.activeElement).toBe(checkInButton('b-nova'));
  });

  it('UX-MB-11 (US-011-AC1): at grace expiry the offer ends (state D); safety re-fetch at G + 65 s → Auto-released, announced', async () => {
    await openDemo();
    await vi.advanceTimersByTimeAsync(30_000); // 10:06:00 = G
    await render();
    const orion = card('b-orion');
    expect(orion.getAttribute('data-state')).toBe('D');
    expect(checkInButton('b-orion')).toBeNull();
    expect(text('[data-testid="checkin-closed"]', orion)).toBe(
      'Check-in closed at 10:06 — checking whether the room is in use.',
    );

    await vi.advanceTimersByTimeAsync(SAFETY_REFETCH_MS);
    await render();
    const released = { ...ORION, status: 'AutoReleased' as const, effectiveEndUtc: '2026-11-28T09:06:07Z' };
    mine().flush([released, POLARIS, NOVA]);
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Auto-released');
    expect(text('[data-testid="released-at"]', card('b-orion'))).toBe('Released at 10:06 — no one checked in.');
    expect(el.querySelector('[data-testid="upcoming-list"] [data-booking-card="b-orion"]')).not.toBeNull(); // D-3
    expect(announce).toHaveBeenCalledWith('Your booking for Orion was released — no one checked in.');
  });

  it('UX-MB-13 (US-012-AC2/AC3): check-in-closed / invalid-state / 403 → verbatim or spec copy, B2 re-fetched; never focus on body', async () => {
    await openDemo();
    checkInButton('b-orion')!.focus();
    checkInButton('b-orion')!.click();
    await render();
    http
      .expectOne(ApiPaths.checkIn('b-orion'))
      .flush(problem(409, 'booking.invalid-state', 'Booking was released'), { status: 409, statusText: 'Conflict' });
    await render();
    expect(text('[data-testid="card-error"]', card('b-orion'))).toBe('Booking was released');
    const released = { ...ORION, status: 'AutoReleased' as const, effectiveEndUtc: '2026-11-28T09:06:07Z' };
    mine().flush([released, POLARIS, NOVA]);
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Auto-released');
    expect(checkInButton('b-orion')).toBeNull();
    expect(document.activeElement).toBe(status('b-orion')); // control vanished → status line

    lastList = [ORION];
    fixture.destroy();
    await open(lastList);
    checkInButton('b-orion')!.click();
    await render();
    http.expectOne(ApiPaths.checkIn('b-orion')).flush(problem(403, 'auth.forbidden', 'Forbidden'), {
      status: 403,
      statusText: 'Forbidden',
    });
    await render();
    expect(text('[data-testid="card-error"]')).toBe('You can only check in to your own bookings.');
    mine().flush([ORION]);
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Confirmed'); // unchanged

    checkInButton('b-orion')!.click();
    await render();
    expect(el.querySelector('[data-testid="card-error"]')).toBeNull(); // cleared by the next action
    http
      .expectOne(ApiPaths.checkIn('b-orion'))
      .flush(problem(409, 'booking.check-in-closed', 'Check-in closed at 10:06'), { status: 409, statusText: 'Conflict' });
    await render();
    expect(text('[data-testid="card-error"]')).toBe('Check-in closed at 10:06');
    mine().flush([ORION]);
    await render();
  });

  it('UX-MB-13: network keeps the button (idempotent retry); 5xx copy; 429 disables Check in for Retry-After', async () => {
    lastList = [ORION];
    await open(lastList);
    checkInButton('b-orion')!.click();
    await render();
    http.expectOne(ApiPaths.checkIn('b-orion')).error(new ProgressEvent('error'), { status: 0 });
    await render();
    expect(text('[data-testid="card-error"]')).toBe("Can't reach SpacePulse. You may not be checked in yet. Try again.");
    expect(checkInButton('b-orion')).not.toBeNull();

    checkInButton('b-orion')!.click();
    await render();
    http.expectOne(ApiPaths.checkIn('b-orion')).flush(problem(503, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="card-error"]')).toBe('Check-in failed. Your booking is unchanged. Try again.');

    checkInButton('b-orion')!.click();
    await render();
    http.expectOne(ApiPaths.checkIn('b-orion')).flush(problem(429, 'request.rate-limited'), {
      status: 429,
      statusText: 'Too Many Requests',
      headers: { 'Retry-After': '3' },
    });
    await render();
    expect(text('[data-testid="card-error"]')).toBe('Too many requests. Try again in a moment.');
    expect(checkInButton('b-orion')?.getAttribute('aria-disabled')).toBe('true');
    checkInButton('b-orion')!.click();
    http.expectNone(ApiPaths.checkIn('b-orion'));
    await vi.advanceTimersByTimeAsync(3_000);
    await render();
    expect(checkInButton('b-orion')?.getAttribute('aria-disabled')).toBeNull();
  });

  it('§10.5 MyBookingChanged: replaces the card in place, announcements coalesced ≤ 1 per 10 s, own-cancel echo silent', async () => {
    await openDemo();
    const conn = await connectHub();
    announce.mockClear();
    const presence = { ...ORION, status: 'CheckedIn' as const, checkIn: { atUtc: '2026-11-28T09:05:40Z', method: 'Presence' as const } };
    conn.emit(RoomStatusHubMethods.myBookingChanged, { contractVersion: 1, reason: 'CheckedIn', booking: presence, pushedAtUtc: 'x' });
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Checked in');
    expect(text('[data-testid="checked-in-at"]', card('b-orion'))).toBe(
      'Checked in at 10:05 — presence detected by the room sensor.',
    );
    expect(announce).toHaveBeenLastCalledWith('Checked in to Orion — presence detected by the room sensor.');

    const unconfirmedNova = { ...NOVA, flags: ['UnconfirmedSensorUnknown'] };
    const cancelledByFm = booking({
      bookingId: 'b-new',
      roomId: 'vega',
      startUtc: '2026-12-01T09:30:00Z',
      endUtc: '2026-12-01T10:30:00Z',
      status: 'Cancelled',
      cancelReason: 'Room maintenance',
    });
    conn.emit(RoomStatusHubMethods.myBookingChanged, { contractVersion: 1, reason: 'Unconfirmed', booking: unconfirmedNova, pushedAtUtc: 'x' });
    conn.emit(RoomStatusHubMethods.myBookingChanged, { contractVersion: 1, reason: 'Cancelled', booking: cancelledByFm, pushedAtUtc: 'x' });
    await render();
    expect(card('b-new')).not.toBeNull(); // inserted (inside the B2 window)
    expect(announce).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(PUSH_ANNOUNCE_INTERVAL_MS);
    expect(announce).toHaveBeenLastCalledWith('2 updates on your bookings.');
  });

  it('UX-MB-14: hub lost ≥ 10 s → paused notice (announced once); reconnect → B2 re-fetched → restored for 5 s', async () => {
    await openDemo();
    const conn = await connectHub();
    conn.drop();
    await vi.advanceTimersByTimeAsync(PAUSE_AFTER_MS);
    await render();
    expect(text('[data-testid="live-banner"]')).toBe('Live updates paused. Booking statuses may be out of date.');
    expect(el.querySelector('[data-testid="live-banner"]')?.getAttribute('role')).toBeNull();
    expect(announce).toHaveBeenCalledWith('Live updates paused.');
    expect(checkInButton('b-orion')).not.toBeNull(); // still works while paused

    conn.reconnect();
    await render();
    mine().flush([...lastList]);
    await render();
    expect(text('[data-testid="live-banner"]')).toBe('Live updates restored.');
    expect(announce).toHaveBeenCalledWith('Live updates restored.');
    await vi.advanceTimersByTimeAsync(NOTICE_RESTORED_HIDE_MS);
    await render();
    expect(el.querySelector('[data-testid="live-banner"]')).toBeNull();
    expect(announce.mock.calls.filter((call: unknown[]) => call[0] === 'Live updates paused.')).toHaveLength(1);
  });

  it('push during load (review F03): a MyBookingChanged received while B2 is in flight survives the older response', async () => {
    await openDemo();
    const conn = await connectHub();
    conn.drop();
    conn.reconnect(); // connected$ → background B2 in flight
    await render();
    const inFlight = mine();

    const presence = { ...ORION, status: 'CheckedIn' as const, checkIn: { atUtc: '2026-11-28T09:05:40Z', method: 'Presence' as const } };
    const added = booking({ bookingId: 'b-new', roomId: 'vega', startUtc: '2026-12-01T09:30:00Z', endUtc: '2026-12-01T10:30:00Z' });
    conn.emit(RoomStatusHubMethods.myBookingChanged, { contractVersion: 1, reason: 'CheckedIn', booking: presence, pushedAtUtc: 'x' });
    conn.emit(RoomStatusHubMethods.myBookingChanged, { contractVersion: 1, reason: 'Created', booking: added, pushedAtUtc: 'x' });
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Checked in');

    inFlight.flush([ORION, POLARIS, NOVA]); // generated before the pushes
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Checked in');
    expect(card('b-new')).not.toBeNull();

    // A later load (after the pushes) is authoritative again.
    conn.drop();
    conn.reconnect();
    await render();
    mine().flush([ORION, POLARIS, NOVA]);
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Confirmed');
    expect(el.querySelector('[data-booking-card="b-new"]')).toBeNull();
  });

  it('push during load (review F03): the safety re-fetch is not swallowed by a user load already in flight', async () => {
    await openDemo();
    await vi.advanceTimersByTimeAsync(30_000); // 10:06:00 = G → Orion in state D, safety re-fetch at G + 65 s
    await render();
    expect(card('b-orion').getAttribute('data-state')).toBe('D');

    await vi.advanceTimersByTimeAsync(SAFETY_REFETCH_MS - 1_000);
    (fixture.componentInstance as unknown as { load(mode: string): void }).load('retry'); // user load in flight
    await render();
    const userLoad = mine();
    await vi.advanceTimersByTimeAsync(1_000); // safety timer fires during the user load
    await render();
    // `mine()` took the user load off the open list: no second B2 was sent — the safety re-fetch is queued.
    expect(http.match((r) => r.url === ApiPaths.bookingsMine).filter((r) => !r.cancelled)).toHaveLength(0);
    userLoad.flush([ORION, POLARIS, NOVA]); // started before G + 65 s: still Confirmed
    await render();

    const released = { ...ORION, status: 'AutoReleased' as const, effectiveEndUtc: '2026-11-28T09:06:07Z' };
    mine().flush([released, POLARIS, NOVA]); // the queued safety re-fetch
    await render();
    expect(text('[data-testid="booking-status"]', card('b-orion'))).toBe('Auto-released');
    expect(announce).toHaveBeenCalledWith('Your booking for Orion was released — no one checked in.');
  });
});
