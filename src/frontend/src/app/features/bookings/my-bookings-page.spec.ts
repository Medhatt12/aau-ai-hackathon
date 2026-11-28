import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Routes } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiPaths, Booking } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { booking, HTML_PAYLOAD, SEED_ROOMS } from '../../testing/booking-fixtures';
import { DummyPage, flushLive, flushTimers, ignoreHealthPings, problem, settle, testProviders } from '../../testing/test-helpers';
import { MyBookingsPage, TICK_MS } from './my-bookings-page';

const NOW = new Date('2026-11-30T08:02:00Z'); // Mon 30 Nov 09:02 Vienna
const ROUTES: Routes = [
  { path: 'bookings', component: MyBookingsPage },
  { path: '**', component: DummyPage },
];

const VEGA_FUTURE = booking({
  bookingId: 'b-vega',
  roomId: 'vega',
  startUtc: '2026-12-01T09:30:00Z',
  endUtc: '2026-12-01T10:30:00Z',
  title: 'Sprint review',
});
const ORION_STARTED = booking({
  bookingId: 'b-orion',
  roomId: 'orion',
  startUtc: '2026-11-30T08:00:00Z',
  endUtc: '2026-11-30T09:00:00Z',
  attendees: 2,
});
const LYRA_CANCELLED = booking({
  bookingId: 'b-lyra',
  roomId: 'lyra',
  startUtc: '2026-12-03T13:00:00Z',
  endUtc: '2026-12-03T14:00:00Z',
  effectiveEndUtc: '2026-11-29T10:00:00Z',
  attendees: 8,
  status: 'Cancelled',
  cancelReason: 'Room maintenance',
});
const ATLAS_PAST = booking({
  bookingId: 'b-atlas',
  roomId: 'atlas',
  startUtc: '2026-11-23T09:00:00Z',
  endUtc: '2026-11-23T10:00:00Z',
  attendees: 1,
  status: 'Completed',
});

describe('MyBookingsPage', () => {
  let harness: RouterTestingHarness;
  let http: HttpTestingController;
  let el: HTMLElement;
  let announce: ReturnType<typeof vi.spyOn>;

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] });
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

  async function open(): Promise<void> {
    harness = await RouterTestingHarness.create('/bookings');
    el = harness.routeNativeElement as HTMLElement;
    flushTimers(http);
  }

  async function render(): Promise<void> {
    harness.detectChanges();
    await settle();
    harness.detectChanges();
    await harness.fixture.whenStable();
  }

  function mineRequest(): TestRequest {
    return http.expectOne((r) => r.url === ApiPaths.bookingsMine);
  }

  async function flush(list: Booking[], withCatalog = true): Promise<void> {
    mineRequest().flush(list);
    if (withCatalog) flushLive(http, ApiPaths.rooms, SEED_ROOMS);
    await render();
  }

  const text = (selector: string, root: ParentNode = el): string =>
    (root.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const cards = (list: 'upcoming-list' | 'past-list'): Element[] =>
    Array.from(el.querySelectorAll(`[data-testid="${list}"] [data-testid="booking-card"]`));
  const button = (label: string): HTMLButtonElement | undefined =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find(
      (b) => b.textContent?.replace(/\s+/g, ' ').trim() === label,
    );

  it('UX-MB-01/02 (US-006-AC1): Upcoming and Past 7 days, ascending by start, with status labels and reason', async () => {
    await open();
    const req = mineRequest();
    expect(req.request.params.get('fromUtc')).toBe('2026-11-23T08:02:00.000Z');
    expect(req.request.params.get('toUtc')).toBe('2026-12-14T23:00:00.000Z');
    req.flush([ATLAS_PAST, ORION_STARTED, VEGA_FUTURE, LYRA_CANCELLED]);
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    await render();

    expect(text('h1')).toBe('My bookings');
    expect(text('#upcoming-heading')).toBe('Upcoming (3)');
    expect(text('#past-heading')).toBe('Past 7 days (1)');
    expect(cards('upcoming-list').map((c) => text('h3', c))).toEqual(['Orion', 'Vega', 'Lyra']);
    expect(cards('past-list').map((c) => text('h3', c))).toEqual(['Atlas']);

    const [orion, vega, lyra] = cards('upcoming-list');
    expect(text('[data-testid="booking-when"]', vega)).toBe('Tue 1 Dec · 10:30–11:30 · 4 people');
    expect(text('[data-testid="booking-title"]', vega)).toBe('Sprint review');
    expect(text('[data-testid="booking-status"]', vega)).toBe('Confirmed');
    expect(vega.querySelector('[data-testid="booking-status"]')?.getAttribute('tabindex')).toBe('-1');
    expect(text('button', vega)).toBe('Cancel booking, Vega, Tue 1 Dec 10:30–11:30');

    expect(text('[data-testid="booking-when"]', orion)).toBe('Mon 30 Nov · 09:00–10:00 · 2 people');
    expect(text('[data-testid="started-helper"]', orion)).toBe('Started — can no longer be cancelled.');
    expect(orion.querySelector('button')).toBeNull();

    expect(text('[data-testid="booking-status"]', lyra)).toBe('Cancelled');
    expect(text('[data-testid="cancel-reason"]', lyra)).toBe('Reason: Room maintenance');
    expect(lyra.querySelector('button')).toBeNull();

    expect(text('[data-testid="booking-when"]', cards('past-list')[0])).toBe('Mon 23 Nov · 10:00–11:00 · 1 person');
    expect(text('[data-testid="booking-status"]', cards('past-list')[0])).toBe('Completed');

    // UX-MB-07 (ITER-02 wording): still no release, countdown or EcoPoints UI.
    for (const word of ['Release room early', 'EcoPoints', 'Releases in']) expect(el.textContent).not.toContain(word);
  });

  it('SR-BKG-14 MyBookings_RendersHtmlTitleAsText and MyBookings_RendersHtmlReasonAsText', async () => {
    await open();
    await flush([{ ...LYRA_CANCELLED, title: HTML_PAYLOAD, cancelReason: HTML_PAYLOAD }]);
    expect(text('[data-testid="booking-title"]')).toBe(HTML_PAYLOAD);
    expect(text('[data-testid="cancel-reason"]')).toBe(`Reason: ${HTML_PAYLOAD}`);
    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('[data-testid="booking-card"] b')).toBeNull();
  });

  it('UX-MB-03: Cancel disappears when the 30-s re-evaluation crosses the start', async () => {
    await open();
    const soon = booking({ bookingId: 'b-soon', startUtc: '2026-11-30T08:02:20Z', endUtc: '2026-11-30T09:00:00Z' });
    await flush([soon]);
    expect(el.querySelector('[data-cancel-booking="b-soon"]')).not.toBeNull();
    vi.advanceTimersByTime(TICK_MS);
    await render();
    expect(el.querySelector('[data-cancel-booking="b-soon"]')).toBeNull();
    expect(text('[data-testid="started-helper"]')).toBe('Started — can no longer be cancelled.');
  });

  it('CR-F2-04: when a booking ends while the page is open it moves to Past as Completed without the Started helper', async () => {
    await open();
    await flush([ORION_STARTED]); // 08:00–09:00Z, now 08:02Z → running
    const [orion] = cards('upcoming-list');
    expect(text('[data-testid="booking-status"]', orion)).toBe('Confirmed');
    expect(text('[data-testid="started-helper"]', orion)).toBe('Started — can no longer be cancelled.');

    vi.advanceTimersByTime(60 * 60_000); // 09:02Z: ended
    await render();
    expect(cards('upcoming-list')).toHaveLength(0);
    const [past] = cards('past-list');
    expect(text('[data-testid="booking-status"]', past)).toBe('Completed');
    expect(past.querySelector('[data-testid="started-helper"]')).toBeNull();
    expect(past.querySelector('button')).toBeNull();
  });

  it('UX-MB-04 (US-006-AC2): dialog focuses Keep booking; Esc returns focus; Cancel → status in place, focused, announced', async () => {
    await open();
    await flush([ORION_STARTED, VEGA_FUTURE]);
    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-vega"]')!.click();
    await render();
    const dialog = el.querySelector<HTMLDialogElement>('dialog[data-testid="cancel-dialog"]')!;
    expect(text('#cancel-dialog-title')).toBe('Cancel booking?');
    expect(text('[data-testid="cancel-dialog-summary"]')).toBe('Vega · Tue 1 Dec, 10:30–11:30');
    expect(text('#cancel-dialog-body p:last-child')).toBe('The room becomes available to others right away.');
    expect(el.querySelector('#cancel-reason')).toBeNull(); // no reason for own bookings
    expect(document.activeElement).toBe(button('Keep booking'));

    dialog.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await render();
    expect(el.querySelector('dialog')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('[data-cancel-booking="b-vega"]'));

    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-vega"]')!.click();
    await render();
    button('Cancel booking')!.click();
    await render();
    const post = http.expectOne(ApiPaths.cancelBooking('b-vega'));
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({});
    expect(button('Cancelling…')?.getAttribute('aria-busy')).toBe('true');
    post.flush({ ...VEGA_FUTURE, status: 'Cancelled', effectiveEndUtc: NOW.toISOString() });
    await render();

    expect(el.querySelector('dialog')).toBeNull();
    const [, vega] = cards('upcoming-list');
    expect(text('h3', vega)).toBe('Vega'); // card stays in place
    expect(text('[data-testid="booking-status"]', vega)).toBe('Cancelled');
    expect(vega.querySelector('button')).toBeNull();
    expect(document.activeElement).toBe(vega.querySelector('[data-testid="booking-status"]'));
    expect(announce).toHaveBeenCalledWith('Booking for Vega on Tue 1 Dec cancelled.');
  });

  it('UX-MB-05 (US-006-AC4): 409 invalid-state → message, only Close, list re-fetched', async () => {
    await open();
    await flush([VEGA_FUTURE]);
    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-vega"]')!.click();
    await render();
    button('Cancel booking')!.click();
    await render();
    http
      .expectOne(ApiPaths.cancelBooking('b-vega'))
      .flush(problem(409, 'booking.invalid-state', 'Booking has already started'), { status: 409, statusText: 'Conflict' });
    await render();
    expect(text('[data-testid="dialog-error"]')).toBe('Booking has already started');
    expect(document.activeElement).toBe(el.querySelector('[data-testid="dialog-error"]'));
    expect(button('Cancel booking')).toBeUndefined();
    expect(button('Close')).toBeDefined();
    mineRequest().flush([VEGA_FUTURE]);
    await render();
  });

  it('UX-MB-05: network error → "Try again" retries the same cancel', async () => {
    await open();
    await flush([VEGA_FUTURE]);
    el.querySelector<HTMLButtonElement>('[data-cancel-booking="b-vega"]')!.click();
    await render();
    button('Cancel booking')!.click();
    await render();
    http.expectOne(ApiPaths.cancelBooking('b-vega')).error(new ProgressEvent('error'), { status: 0 });
    await render();
    expect(text('[data-testid="dialog-error"]')).toBe("Can't reach SpacePulse. Your booking may be unchanged. Try again.");
    button('Try again')!.click();
    await render();
    http.expectOne(ApiPaths.cancelBooking('b-vega')).flush({ ...VEGA_FUTURE, status: 'Cancelled' });
    await render();
    expect(text('[data-testid="booking-status"]')).toBe('Cancelled');
  });

  it('UX-MB-06: empty states', async () => {
    await open();
    await flush([]);
    expect(text('[data-testid="empty-all"] p')).toBe('You have no bookings yet.');
    expect(text('[data-testid="empty-all"] a')).toBe('Find a room');
    expect(el.querySelector('[data-testid="empty-all"] a')?.getAttribute('href')).toBe('/rooms');
  });

  it('UX-MB-06: empty sections keep their headings', async () => {
    await open();
    await flush([ATLAS_PAST]);
    expect(text('#upcoming-heading')).toBe('Upcoming (0)');
    expect(text('[data-testid="empty-upcoming"]')).toBe('No upcoming bookings. Find a room');
    await harness.navigateByUrl('/elsewhere');
    await harness.navigateByUrl('/bookings');
    el = harness.routeNativeElement as HTMLElement;
    await flush([VEGA_FUTURE]);
    expect(text('[data-testid="empty-past"]')).toBe('No bookings in the last 7 days.');
  });

  it('CR-F2-05: a background reload during a user load does not leave the page loading', async () => {
    await open();
    mineRequest().flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click(); // retry in flight
    await render();
    (harness.routeDebugElement!.componentInstance as { load(mode: string): void }).load('background');
    await render();
    const live = http.match((r) => r.url === ApiPaths.bookingsMine).filter((r) => !r.cancelled);
    expect(live).toHaveLength(1);
    live[0].flush([VEGA_FUTURE]);
    flushLive(http, ApiPaths.rooms, SEED_ROOMS);
    await render();
    expect(el.querySelector('[aria-busy]')).toBeNull();
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
    expect(cards('upcoming-list')).toHaveLength(1);
    // The background reload was queued, not dropped (review F03): it runs once after the user load.
    mineRequest().flush([VEGA_FUTURE]);
    await render();
    expect(el.querySelector('[aria-busy]')).toBeNull();
    expect(cards('upcoming-list')).toHaveLength(1);
  });

  it('UX-MB-06: load error → PageAlert; "Try again" failure is an alert', async () => {
    await open();
    mineRequest().flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="page-alert-message"]')).toBe("Your bookings couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();
    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    mineRequest().flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(el.querySelector('[role="alert"]')?.textContent?.trim()).toBe("Your bookings couldn't be loaded.");
    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await flush([VEGA_FUTURE]);
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
  });
});
