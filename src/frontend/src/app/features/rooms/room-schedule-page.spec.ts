import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Title } from '@angular/platform-browser';
import { Router, Routes } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiPaths, Me, ScheduleItem } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { AuthService } from '../../core/auth/auth.service';
import { booking, HTML_PAYLOAD, scheduleItem, SEED_ROOMS } from '../../testing/booking-fixtures';
import { DummyPage, flushLive, EMMA, FELIX, ignoreHealthPings, problem, settle, testProviders } from '../../testing/test-helpers';
import { DATE_COMMIT_DELAY_MS, RoomSchedulePage } from './room-schedule-page';

const NOW = new Date('2026-11-30T08:02:00Z'); // Mon 30 Nov 09:02 Vienna
const ROUTES: Routes = [
  { path: 'rooms/:roomId', component: RoomSchedulePage },
  { path: '**', component: DummyPage },
];

const BEN_BOOKING_EMMA_VIEW = scheduleItem({ startUtc: '2026-12-01T09:00:00Z', endUtc: '2026-12-01T10:00:00Z' });
const EMMA_OWN = scheduleItem({
  bookingId: 'own-1',
  startUtc: '2026-12-01T13:00:00Z',
  endUtc: '2026-12-01T14:00:00Z',
  title: 'Sprint review',
  bookerDisplayName: 'Emma',
  isOwn: true,
});

describe('RoomSchedulePage', () => {
  let harness: RouterTestingHarness;
  let http: HttpTestingController;
  let el: HTMLElement;
  let announce: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] });
    vi.setSystemTime(NOW);
    TestBed.configureTestingModule({ providers: testProviders(ROUTES) });
    http = TestBed.inject(HttpTestingController);
    announce = vi.spyOn(TestBed.inject(Announcer), 'announce');
  });

  afterEach(() => {
    ignoreHealthPings(http);
    http.verify({ ignoreCancelled: true }); // forkJoin cancels R1 when R2/R3/B2 fails
    vi.useRealTimers();
  });

  async function signIn(user: Me): Promise<void> {
    const restore = TestBed.inject(AuthService).ensureSession();
    http.expectOne(ApiPaths.me).flush(user);
    await restore;
  }

  async function open(user: Me, url = '/rooms/orion?date=2026-12-01'): Promise<void> {
    await signIn(user);
    harness = await RouterTestingHarness.create(url);
    el = harness.routeNativeElement as HTMLElement;
  }

  async function render(): Promise<void> {
    harness.detectChanges();
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
  }

  function scheduleRequest(roomId = 'orion'): TestRequest {
    return http.expectOne((r) => r.url === ApiPaths.schedule(roomId));
  }

  async function flush(items: ScheduleItem[], withCatalog = true): Promise<void> {
    scheduleRequest().flush(items);
    if (withCatalog) flushLive(http, ApiPaths.rooms, SEED_ROOMS);
    await render();
  }

  const wait = (ms: number): Promise<void> => new Promise((resolve) => setTimeout(resolve, ms));
  const text = (selector: string): string =>
    (el.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const rows = (): string[] =>
    Array.from(el.querySelectorAll('[data-testid="schedule-row"]')).map((n) =>
      (n.textContent ?? '').replace(/\s+/g, ' ').trim(),
    );
  const button = (label: string): HTMLButtonElement | undefined =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.replace(/\s+/g, ' ').trim() === label,
    );

  it("UX-BK-10 (US-003-AC6): Emma sees 'Booked 10:00–11:00' without name/title and her own booking via isOwn", async () => {
    await open(EMMA);
    const req = scheduleRequest();
    expect(req.request.params.get('fromUtc')).toBe('2026-12-01T06:00:00.000Z');
    expect(req.request.params.get('toUtc')).toBe('2026-12-01T21:00:00.000Z');
    req.flush([BEN_BOOKING_EMMA_VIEW, EMMA_OWN]);
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    await render();

    expect(text('h1')).toBe('Orion');
    expect(TestBed.inject(Title).getTitle()).toBe('Orion schedule — SpacePulse');
    expect(text('[data-testid="room-facts"]')).toBe('Capacity 6 · Display');
    expect(text('#schedule-heading')).toBe('Schedule for Tue 1 Dec');
    expect(rows()).toEqual([
      'Available 07:00–10:00',
      'Booked 10:00–11:00',
      'Available 11:00–14:00',
      'Your booking 14:00–15:00 Sprint review',
      'Available 15:00–22:00',
    ]);
    expect(el.textContent).not.toContain('Ben');
    expect(el.textContent).not.toContain('Free');
    expect(el.querySelectorAll('[data-cancel-booking]').length).toBe(0);
    expect(el.textContent?.replace(/\s+/g, ' ')).toContain('To change your own bookings, go to My bookings.');
    expect(el.querySelector('ol[data-testid="schedule-list"]')).not.toBeNull();
    expect(document.activeElement).toBe(el.querySelector('h1'));
  });

  it('UX-BK-10: day stepper bounds today … +14 with helper text; date change reloads and is announced', async () => {
    await open(EMMA, '/rooms/orion');
    await flush([]);
    expect(text('#schedule-heading')).toBe('Schedule for Mon 30 Nov');
    expect(el.textContent).toContain('Earlier times today have passed.');
    expect(rows()).toEqual(['Available 09:00–22:00']);
    expect(button('Previous day')?.disabled).toBe(true);
    expect(text('#schedule-bounds')).toBe('Schedules are shown from today up to 14 days ahead.');

    button('Next day')!.click();
    await render();
    const req = scheduleRequest();
    expect(req.request.params.get('fromUtc')).toBe('2026-12-01T06:00:00.000Z');
    req.flush([]);
    await render();
    expect(text('#schedule-heading')).toBe('Schedule for Tue 1 Dec');
    expect(announce).toHaveBeenCalledWith('Schedule for Tue 1 Dec loaded.');
    expect(button('Previous day')?.disabled).toBe(false);

    // Out-of-range dates typed into the field are ignored.
    const date = el.querySelector<HTMLInputElement>('#schedule-date')!;
    date.value = '2026-12-20';
    date.dispatchEvent(new Event('change'));
    date.dispatchEvent(new Event('blur'));
    await render();
    http.expectNone((r) => r.url === ApiPaths.schedule('orion'));
    expect(date.value).toBe('2026-12-20'); // UX-F2-03: the user's value is kept, not silently reverted
    expect(date.getAttribute('aria-invalid')).toBe('true');
  });

  it('UX-F2-03: typing a date loads and announces once, only for a complete in-range date; out of range → field error', async () => {
    await open(EMMA);
    await flush([]);
    announce.mockClear();
    const date = el.querySelector<HTMLInputElement>('#schedule-date')!;
    const type = async (value: string): Promise<void> => {
      date.value = value;
      date.dispatchEvent(new Event('change'));
      await render();
    };

    // Partial entry (browser reports '') and a year being typed (complete but out of range).
    await type('');
    await type('0002-12-05'); // years < 100 are treated as still being typed
    expect(date.getAttribute('aria-invalid')).toBeNull();
    await type('0202-12-05');
    expect(date.value).toBe('0202-12-05');
    expect(date.getAttribute('aria-invalid')).toBe('true');
    expect(date.getAttribute('aria-describedby')).toBe('schedule-bounds');
    expect(text('[data-testid="schedule-date-error"]')).toBe('Schedules are shown from today up to 14 days ahead.');
    await type('2027-12-05');
    expect(date.getAttribute('aria-invalid')).toBe('true');
    await wait(DATE_COMMIT_DELAY_MS + 50);
    await render();
    http.expectNone((r) => r.url === ApiPaths.schedule('orion'));

    // Complete in-range date: one load after the quiet period, error cleared.
    await type('2026-12-05');
    expect(date.getAttribute('aria-invalid')).toBeNull();
    expect(el.querySelector('[data-testid="schedule-date-error"]')).toBeNull();
    http.expectNone((r) => r.url === ApiPaths.schedule('orion'));
    await wait(DATE_COMMIT_DELAY_MS + 50);
    await render();
    const req = scheduleRequest();
    expect(req.request.params.get('fromUtc')).toBe('2026-12-05T06:00:00.000Z');
    req.flush([]);
    await render();
    expect(text('#schedule-heading')).toBe('Schedule for Sat 5 Dec');
    expect(announce).toHaveBeenCalledTimes(1);
    expect(announce).toHaveBeenCalledWith('Schedule for Sat 5 Dec loaded.');

    // Blur / Enter commit at once; committing the shown day again does nothing.
    await type('2026-12-06');
    date.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    date.dispatchEvent(new Event('blur'));
    await wait(DATE_COMMIT_DELAY_MS + 50);
    await render();
    scheduleRequest().flush([]);
    await render();
    expect(announce).toHaveBeenCalledTimes(2);
  });

  it('CR-F2-05: a background reload during a user load does not leave the schedule loading', async () => {
    await open(FELIX);
    await flush([]);
    button('Next day')!.click(); // user load (date) in flight
    await render();
    (harness.routeDebugElement!.componentInstance as { load(mode: string): void }).load('background');
    await render();
    const live = http.match((r) => r.url === ApiPaths.schedule('orion')).filter((r) => !r.cancelled);
    expect(live).toHaveLength(1);
    live[0].flush([]);
    await render();
    expect(el.querySelector('section[aria-busy]')).toBeNull();
    expect(text('#schedule-heading')).toBe('Schedule for Wed 2 Dec');
    expect(rows()).toEqual(['Available 07:00–22:00']);
  });

  it('"Back to results" restores the remembered search from router state', async () => {
    await signIn(EMMA);
    harness = await RouterTestingHarness.create();
    await TestBed.inject(Router).navigate(['/rooms', 'orion'], {
      queryParams: { date: '2026-12-01' },
      state: { search: { date: '2026-12-01', start: '10:30', end: '11:30', people: '4' } },
    });
    harness.detectChanges();
    el = harness.routeNativeElement as HTMLElement;
    await flush([]);
    expect(el.querySelector('[data-testid="back-to-results"]')?.getAttribute('href')).toBe(
      '/rooms?date=2026-12-01&start=10:30&end=11:30&people=4',
    );
  });

  it('UX-BK-11 (US-006-AC3): Felix cancels another user\'s booking with a required reason', async () => {
    await open(FELIX);
    await flush([
      scheduleItem({
        bookingId: 'b-1',
        startUtc: '2026-12-01T09:00:00Z',
        endUtc: '2026-12-01T10:00:00Z',
        title: 'Sprint review',
        bookerDisplayName: 'Emma',
      }),
      scheduleItem({ bookingId: 'b-2', startUtc: '2026-12-01T11:00:00Z', endUtc: '2026-12-01T12:00:00Z', status: 'CheckedIn' }),
    ]);
    expect(rows()[1]).toBe('Booked 10:00–11:00 Sprint review · Emma Cancel booking, Booked 10:00–11:00');
    expect(el.querySelectorAll('[data-cancel-booking]').length).toBe(1);

    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-1"]')!.click();
    await render();
    const dialog = el.querySelector('dialog[data-testid="cancel-dialog"]')!;
    expect(text('#cancel-dialog-title')).toBe("Cancel Emma's booking?");
    expect(text('[data-testid="cancel-dialog-summary"]')).toBe('Orion · Tue 1 Dec, 10:00–11:00 · Sprint review');
    expect(dialog.textContent).toContain('Emma will see your reason in My bookings.');
    expect(text('#cancel-reason-hint')).toBe(
      'State an operational reason; do not include personal or health information.',
    );
    const reason = el.querySelector<HTMLTextAreaElement>('#cancel-reason')!;
    expect(document.activeElement).toBe(reason);
    expect(reason.maxLength).toBe(200);

    // Blank reason → field error, no request.
    reason.value = '   ';
    reason.dispatchEvent(new Event('input'));
    button('Cancel booking')!.click();
    await render();
    http.expectNone(ApiPaths.cancelBooking('b-1'));
    expect(text('#cancel-reason-error')).toBe('Enter a reason for cancelling');
    expect(reason.getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(reason);

    reason.value = 'Room maintenance';
    reason.dispatchEvent(new Event('input'));
    button('Cancel booking')!.click();
    await render();
    const post = http.expectOne(ApiPaths.cancelBooking('b-1'));
    expect(post.request.body).toEqual({ reason: 'Room maintenance' });
    expect(button('Cancelling…')).toBeDefined();
    post.flush(
      booking({
        bookingId: 'b-1',
        roomId: 'orion',
        startUtc: '2026-12-01T09:00:00Z',
        endUtc: '2026-12-01T10:00:00Z',
        status: 'Cancelled',
        cancelReason: 'Room maintenance',
      }),
    );
    await render();
    expect(el.querySelector('dialog')).toBeNull();
    expect(announce).toHaveBeenCalledWith('Booking cancelled. Reason recorded.');
    expect(document.activeElement).toBe(el.querySelector('#schedule-heading'));
    scheduleRequest().flush([]);
    await render();
    expect(rows()).toEqual(['Available 07:00–22:00']);
  });

  it('SR-BKG-14 RoomSchedule_AsFm_RendersHtmlTitleAsText', async () => {
    await open(FELIX);
    await flush([
      scheduleItem({
        bookingId: 'b-1',
        startUtc: '2026-12-01T09:00:00Z',
        endUtc: '2026-12-01T10:00:00Z',
        title: HTML_PAYLOAD,
        bookerDisplayName: '<i>Emma</i>',
      }),
    ]);
    const details = el.querySelector('[data-testid="schedule-details"]')!;
    expect(details.textContent).toContain(HTML_PAYLOAD);
    expect(details.textContent).toContain('<i>Emma</i>');
    expect(el.querySelector('img')).toBeNull();
    expect(details.querySelector('b, i')).toBeNull();
  });

  it('FM: started bookings get no Cancel button (US-006-AC4)', async () => {
    vi.setSystemTime(new Date('2026-11-30T09:20:00Z')); // 10:20 Vienna
    await open(FELIX, '/rooms/orion');
    await flush([
      scheduleItem({ bookingId: 'b-1', startUtc: '2026-11-30T09:00:00Z', endUtc: '2026-11-30T10:00:00Z', bookerDisplayName: 'Emma' }),
    ]);
    expect(rows()[0]).toBe('Booked 10:00–11:00 Emma');
    expect(el.querySelector('[data-cancel-booking]')).toBeNull();
  });

  it('FM cancel 409 invalid-state → message, only Close, schedule reloaded; Close returns focus', async () => {
    await open(FELIX);
    const item = scheduleItem({ bookingId: 'b-1', startUtc: '2026-12-01T09:00:00Z', endUtc: '2026-12-01T10:00:00Z' });
    await flush([item]);
    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-1"]')!.click();
    await render();
    expect(text('#cancel-dialog-title')).toBe('Cancel this booking?');
    expect(el.querySelector('dialog')?.textContent).toContain('The booker will see your reason in My bookings.');
    const reason = el.querySelector<HTMLTextAreaElement>('#cancel-reason')!;
    reason.value = 'Maintenance';
    reason.dispatchEvent(new Event('input'));
    button('Cancel booking')!.click();
    await render();
    http
      .expectOne(ApiPaths.cancelBooking('b-1'))
      .flush(problem(409, 'booking.invalid-state', 'Booking has already started'), { status: 409, statusText: 'Conflict' });
    await render();
    expect(text('[data-testid="dialog-error"]')).toBe('Booking has already started');
    expect(document.activeElement).toBe(el.querySelector('[data-testid="dialog-error"]'));
    expect(button('Cancel booking')).toBeUndefined();
    scheduleRequest().flush([item]);
    await render();
    button('Close')!.click();
    await render();
    expect(el.querySelector('dialog')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('[data-cancel-booking="b-1"]'));
  });

  it('unknown room → "Room not found" in place with "Go to rooms"', async () => {
    await open(EMMA, '/rooms/mars?date=2026-12-01');
    scheduleRequest('mars').flush(problem(404, 'resource.not-found', 'Room not found'), {
      status: 404,
      statusText: 'Not Found',
    });
    await render();
    expect(text('h1')).toBe('Room not found');
    expect(text('[data-testid="room-not-found"] p')).toBe("This room doesn't exist or was removed.");
    expect(el.querySelector('[data-testid="room-not-found"] a')?.getAttribute('href')).toBe('/rooms');
    expect(text('[data-testid="room-not-found"] a')).toBe('Go to rooms');
    expect(TestBed.inject(Title).getTitle()).toBe('Room not found — SpacePulse');
  });

  it('error state: "The schedule couldn\'t be loaded." with Try again', async () => {
    await open(EMMA);
    scheduleRequest().flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="page-alert-message"]')).toBe("The schedule couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();
    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await flush([]);
    expect(rows()).toEqual(['Available 07:00–22:00']);
  });
});
