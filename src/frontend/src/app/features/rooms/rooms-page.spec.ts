import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, Routes } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { ApiPaths, Room } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { booking, HTML_PAYLOAD, room, SEED_ROOMS } from '../../testing/booking-fixtures';
import { DummyPage, flushLive, ignoreHealthPings, problem, settle, testProviders } from '../../testing/test-helpers';
import { RoomsPage } from './rooms-page';

/** Mon 30 Nov 2026, 09:02 Vienna. D = Tue 1 Dec. */
const NOW = new Date('2026-11-30T08:02:00Z');
const D_URL = '/rooms?date=2026-12-01&start=10:30&end=11:30&people=4';
const ROUTES: Routes = [
  { path: 'rooms', component: RoomsPage },
  { path: '**', component: DummyPage },
];

describe('RoomsPage — Find a room', () => {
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

  async function open(url = D_URL): Promise<void> {
    harness = await RouterTestingHarness.create(url);
    el = harness.routeNativeElement as HTMLElement;
  }

  async function render(): Promise<void> {
    harness.detectChanges();
    await settle();
    harness.detectChanges();
  }

  function availabilityRequest(): TestRequest {
    return http.expectOne((r) => r.url === ApiPaths.availability);
  }

  async function flushSearch(available: Room[], catalog: Room[] | null = SEED_ROOMS): Promise<void> {
    availabilityRequest().flush(available);
    if (catalog) flushLive(http, ApiPaths.rooms, catalog);
    await render();
  }

  const text = (selector: string): string =>
    (el.querySelector(selector)?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const texts = (selector: string): string[] =>
    Array.from(el.querySelectorAll(selector)).map((n) => (n.textContent ?? '').replace(/\s+/g, ' ').trim());
  const button = (label: string): HTMLButtonElement | undefined =>
    Array.from(el.querySelectorAll<HTMLButtonElement>('button')).find((b) => b.textContent?.trim() === label);

  function select(id: string, value: string): void {
    const control = el.querySelector<HTMLSelectElement | HTMLInputElement>(`#${id}`)!;
    control.value = value;
    control.dispatchEvent(new Event('input'));
    control.dispatchEvent(new Event('change'));
  }

  async function submitSearch(): Promise<void> {
    const submit = el.querySelector<HTMLButtonElement>('[data-testid="search-submit"]')!;
    submit.focus();
    submit.click();
    await render();
  }

  async function openDialogFor(name: string): Promise<HTMLDialogElement> {
    button(`Book ${name}`)!.click();
    await render();
    return el.querySelector<HTMLDialogElement>('dialog[data-testid="booking-dialog"]')!;
  }

  it('UX-BK-01/04 (US-003-AC1): URL search → Available rooms, Not available list, too-small note; no live status', async () => {
    await open();
    const req = availabilityRequest();
    expect(req.request.params.get('startUtc')).toBe('2026-12-01T09:30:00.000Z');
    expect(req.request.params.get('endUtc')).toBe('2026-12-01T10:30:00.000Z');
    expect(req.request.params.get('attendees')).toBe('4');
    req.flush([room('lyra'), room('vega')]);
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    await render();

    expect(text('h1')).toBe('Find a room');
    expect(texts('[data-testid="available-rooms"] h3')).toEqual(['Lyra', 'Vega']);
    expect(text('[data-testid="result-summary"]')).toBe('2 rooms available · Tue 1 Dec, 10:30–11:30 · 4 people');
    expect(text('[data-testid="freshness"]')).toContain('Checked at 09:02');
    expect(texts('[data-testid="room-card"] p')[0]).toBe('Capacity 12');
    expect(text('[data-testid="room-card"]')).toContain('Available 10:30–11:30');
    expect(button('Book Lyra')).toBeDefined();
    const schedule = el.querySelector<HTMLAnchorElement>('[data-testid="room-card"] a')!;
    expect(schedule.getAttribute('href')).toBe('/rooms/lyra?date=2026-12-01');
    expect(schedule.textContent?.replace(/\s+/g, ' ').trim()).toBe('View schedule for Lyra');

    expect(texts('[data-testid="unavailable-rooms"] li')).toEqual([
      'Atlas · Capacity 4 · View schedule for Atlas',
      'Cygnus · Capacity 10 · View schedule for Cygnus',
      'Orion · Capacity 6 · View schedule for Orion',
      'Polaris · Capacity 8 · View schedule for Polaris',
    ]);
    expect(text('[data-testid="too-small"]')).toBe('1 room with fewer than 4 seats is not shown.');
    const all = el.textContent ?? '';
    for (const word of ['Free', 'Occupied', 'Unknown', 'SIMULATED', 'Check in']) expect(all).not.toContain(word);
    // Initial load is not announced; focus goes to h1.
    expect(announce).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(el.querySelector('h1'));
  });

  it('defaults without URL parameters: today, next 15-min boundary, +1 h, 1 person; hint shown', async () => {
    await open('/rooms');
    const req = availabilityRequest();
    expect(req.request.params.get('startUtc')).toBe('2026-11-30T08:15:00.000Z'); // 09:15 Vienna
    expect(req.request.params.get('endUtc')).toBe('2026-11-30T09:15:00.000Z');
    expect(req.request.params.get('attendees')).toBe('1');
    req.flush([room('vega')]);
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    await render();
    expect(el.querySelector<HTMLInputElement>('#search-date')?.value).toBe('2026-11-30');
    expect(el.querySelector<HTMLInputElement>('#search-date')?.min).toBe('2026-11-30');
    expect(el.querySelector<HTMLInputElement>('#search-date')?.max).toBe('2026-12-14');
    expect(el.querySelector<HTMLSelectElement>('#search-start')?.value).toBe('09:15');
    expect(el.querySelector<HTMLSelectElement>('#search-end')?.value).toBe('10:15');
    expect(el.querySelectorAll('#search-start option').length).toBe(60);
    expect(el.querySelector('form[role="search"]')?.getAttribute('aria-describedby')).toBe('search-hint');
    expect(text('#search-hint')).toBe('Vienna time. Bookings: 15 min to 4 h, 07:00–22:00, up to 14 days ahead.');
  });

  it('UX-BK-02: changing Start keeps the duration', async () => {
    await open();
    await flushSearch([room('vega')]);
    select('search-start', '13:00');
    await render();
    expect(el.querySelector<HTMLSelectElement>('#search-end')?.value).toBe('14:00');
  });

  it('UX-BK-03 (US-003-AC3): invalid search → ErrorSummary focused, field error, no request, no results, inputs kept', async () => {
    await open();
    await flushSearch([room('vega')]);
    select('search-end', '10:00');
    await submitSearch();
    await harness.fixture.whenStable();

    http.expectNone((r) => r.url === ApiPaths.availability);
    const summary = el.querySelector('[data-testid="error-summary"]');
    expect(summary?.getAttribute('role')).toBe('group');
    expect(text('[data-testid="error-summary"] a')).toBe('End time must be after start time');
    expect(document.activeElement).toBe(summary);
    const end = el.querySelector<HTMLSelectElement>('#search-end')!;
    expect(end.getAttribute('aria-invalid')).toBe('true');
    expect(end.getAttribute('aria-describedby')).toBe('search-end-error');
    expect(text('#search-end-error')).toBe('End time must be after start time');
    expect(end.value).toBe('10:00');
    expect(el.querySelector('#results-heading')).toBeNull();
    expect(el.querySelector('[data-testid="available-rooms"]')).toBeNull();

    // Re-validation on change: the error disappears once fixed.
    select('search-end', '12:00');
    await render();
    expect(el.querySelector('#search-end-error')).toBeNull();
    expect(el.querySelector('[data-testid="error-summary"]')).toBeNull();
  });

  it('UX-BK-03: horizon and people rules name the violated limit', async () => {
    await open();
    await flushSearch([room('vega')]);
    select('search-date', '2026-12-15');
    select('search-people', '0');
    await submitSearch();
    expect(texts('[data-testid="error-summary"] a')).toEqual([
      'Bookings are possible up to 14 days ahead',
      'Enter the number of people (1 or more)',
    ]);
    http.expectNone((r) => r.url === ApiPaths.availability);
  });

  it('URL values that violate a rule are shown with their errors, without a request; focus stays on h1', async () => {
    await open('/rooms?date=2026-12-01&start=11:30&end=10:30&people=4');
    await render();
    http.expectNone((r) => r.url === ApiPaths.availability);
    expect(text('#search-end-error')).toBe('End time must be after start time');
    expect(document.activeElement).toBe(el.querySelector('h1'));
  });

  it('UX-BK-05: a user search announces the summary once, keeps focus on Search and writes the URL (replaceUrl)', async () => {
    await open();
    await flushSearch([room('lyra'), room('vega')]);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    select('search-people', '8');
    await submitSearch();
    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({
        replaceUrl: true,
        queryParams: { date: '2026-12-01', start: '10:30', end: '11:30', people: '8' },
      }),
    );
    const submit = el.querySelector('[data-testid="search-submit"]');
    expect(submit?.textContent?.trim()).toBe('Searching…');
    expect(submit?.getAttribute('aria-busy')).toBe('true');
    // Catalog is cached: only R2 is requested again.
    availabilityRequest().flush([room('lyra')]);
    await render();
    expect(announce).toHaveBeenCalledTimes(1);
    expect(announce).toHaveBeenCalledWith('1 room available for Tue 1 Dec, 10:30–11:30.');
    expect(document.activeElement).toBe(submit);
    expect(text('[data-testid="too-small"]')).toBe('4 rooms with fewer than 8 seats are not shown.');
  });

  it('UX-BK-12: empty states (no room free / too many people / empty catalog)', async () => {
    await open();
    await flushSearch([]);
    expect(text('[data-testid="empty-title"]')).toBe('No rooms are available for Tue 1 Dec, 10:30–11:30 for 4 people.');
    expect(text('[data-testid="empty-state"]')).toContain('Try another time or fewer people.');
    expect(el.querySelector('[data-testid="unavailable-rooms"]')).not.toBeNull();

    select('search-people', '13');
    await submitSearch();
    availabilityRequest().flush([]);
    await render();
    expect(text('[data-testid="empty-title"]')).toBe('No room has 13 or more seats. The largest room has 12.');
    expect(announce).toHaveBeenLastCalledWith('No rooms available for Tue 1 Dec, 10:30–11:30.');
  });

  it('UX-BK-12: R2 failure on load is static; "Try again" failure uses role="alert"; success focuses Available rooms', async () => {
    await open();
    // R2 fails → forkJoin cancels the pending R1 (catalog is requested again with the retry).
    availabilityRequest().flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="page-alert-message"]')).toBe("Rooms couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    availabilityRequest().flush(problem(503, 'server.error'), { status: 503, statusText: 'Error' });
    await render();
    expect(el.querySelector('[role="alert"]')?.textContent?.trim()).toBe("Rooms couldn't be loaded.");

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await flushSearch([room('vega')]);
    await harness.fixture.whenStable();
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('#results-heading'));
  });

  it('R1 failure: available rooms only, other parts omitted silently', async () => {
    await open();
    availabilityRequest().flush([room('vega')]);
    http.expectOne(ApiPaths.rooms).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(texts('[data-testid="available-rooms"] h3')).toEqual(['Vega']);
    expect(el.querySelector('[data-testid="unavailable-rooms"]')).toBeNull();
    expect(el.querySelector('[data-testid="too-small"]')).toBeNull();
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
  });

  it('UX-BK-06 (US-004-AC1): Book → dialog (focus Title) → Confirm → success notice focused, results refreshed silently', async () => {
    await open();
    await flushSearch([room('lyra'), room('vega')]);
    const dialog = await openDialogFor('Vega');
    await harness.fixture.whenStable();

    expect(dialog.hasAttribute('open')).toBe(true);
    expect(dialog.getAttribute('aria-labelledby')).toBe('booking-dialog-title');
    expect(dialog.getAttribute('aria-describedby')).toBe('booking-dialog-facts');
    expect(text('#booking-dialog-title')).toBe('Book Vega');
    expect(texts('#booking-dialog-facts dd')).toEqual(['Tue 1 Dec, 10:30–11:30', '4', 'Vega · Capacity 4']);
    const title = el.querySelector<HTMLInputElement>('#booking-title')!;
    expect(document.activeElement).toBe(title);
    expect(title.maxLength).toBe(100);
    expect(text('#booking-title-hint')).toBe('Visible only to you and facility managers.');

    title.value = '  Sprint review  ';
    title.dispatchEvent(new Event('input'));
    button('Confirm booking')!.click();
    await render();
    const post = http.expectOne(ApiPaths.bookings);
    expect(post.request.method).toBe('POST');
    expect(post.request.body).toEqual({
      roomId: 'vega',
      startUtc: '2026-12-01T09:30:00.000Z',
      endUtc: '2026-12-01T10:30:00.000Z',
      attendees: 4,
      title: 'Sprint review',
    });
    expect(button('Booking…')?.getAttribute('aria-busy')).toBe('true');
    // Double submit blocked while pending.
    button('Booking…')!.click();
    http.expectNone(ApiPaths.bookings);

    post.flush(
      booking({
        bookingId: 'b-1',
        startUtc: '2026-12-01T09:30:00Z',
        endUtc: '2026-12-01T10:30:00Z',
        title: 'Sprint review',
      }),
      { status: 201, statusText: 'Created' },
    );
    await render();
    await harness.fixture.whenStable();

    expect(el.querySelector('dialog')).toBeNull();
    expect(text('#booking-notice-heading')).toBe('Booked: Vega');
    expect(text('[data-testid="booking-success-summary"]')).toBe('Tue 1 Dec, 10:30–11:30 · 4 people · Sprint review');
    expect(document.activeElement).toBe(el.querySelector('#booking-notice-heading'));
    expect(el.querySelector('[data-testid="booking-success"] a')?.getAttribute('href')).toBe('/bookings');

    // Background refresh: Vega moves to "Not available", no announcement, focus untouched.
    availabilityRequest().flush([room('lyra')]);
    await render();
    expect(texts('[data-testid="available-rooms"] h3')).toEqual(['Lyra']);
    expect(text('[data-testid="unavailable-rooms"]')).toContain('Vega · Capacity 4');
    expect(announce).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(el.querySelector('#booking-notice-heading'));

    // Dismiss → focus Available rooms h2.
    el.querySelector<HTMLButtonElement>('[data-testid="booking-success"] button[aria-label="Dismiss"]')!.click();
    await render();
    await harness.fixture.whenStable();
    expect(el.querySelector('[data-testid="booking-success"]')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('#results-heading'));
  });

  it('SR-BKG-14 RoomsPage_RendersHtmlTitleAsText: booking title with markup renders as literal text', async () => {
    await open();
    await flushSearch([room('vega')]);
    await openDialogFor('Vega');
    const title = el.querySelector<HTMLInputElement>('#booking-title')!;
    title.value = HTML_PAYLOAD;
    title.dispatchEvent(new Event('input'));
    button('Confirm booking')!.click();
    await render();
    http
      .expectOne(ApiPaths.bookings)
      .flush(booking({ bookingId: 'b-2', startUtc: '2026-12-01T09:30:00Z', endUtc: '2026-12-01T10:30:00Z', title: HTML_PAYLOAD }));
    await render();
    availabilityRequest().flush([]);
    await render();
    const summary = el.querySelector('[data-testid="booking-success-summary"]')!;
    expect(summary.textContent).toContain(HTML_PAYLOAD);
    expect(el.querySelector('img')).toBeNull();
    expect(summary.querySelector('b')).toBeNull();
  });

  it('blank title is omitted from the B1 request', async () => {
    await open();
    await flushSearch([room('vega')]);
    await openDialogFor('Vega');
    const title = el.querySelector<HTMLInputElement>('#booking-title')!;
    title.value = '   ';
    title.dispatchEvent(new Event('input'));
    button('Confirm booking')!.click();
    await render();
    const post = http.expectOne(ApiPaths.bookings);
    expect('title' in (post.request.body as object)).toBe(false);
    post.flush(booking({ bookingId: 'b-3', startUtc: '2026-12-01T09:30:00Z', endUtc: '2026-12-01T10:30:00Z' }));
    await render();
    availabilityRequest().flush([]);
    await render();
    expect(text('[data-testid="booking-success-summary"]')).toBe('Tue 1 Dec, 10:30–11:30 · 4 people');
  });

  it('UX-BK-07 (US-005-AC1): 409 room-conflict → error focused in dialog, results refreshed, "Show available rooms" focuses h2', async () => {
    await open();
    await flushSearch([room('lyra'), room('vega')]);
    await openDialogFor('Vega');
    const title = el.querySelector<HTMLInputElement>('#booking-title')!;
    title.value = 'Kept';
    title.dispatchEvent(new Event('input'));
    button('Confirm booking')!.click();
    await render();
    http
      .expectOne(ApiPaths.bookings)
      .flush(problem(409, 'booking.room-conflict', 'Room already booked'), { status: 409, statusText: 'Conflict' });
    await render();
    await harness.fixture.whenStable();

    expect(text('[data-testid="dialog-error-heading"]')).toBe('Room already booked');
    expect(text('[data-testid="dialog-error-body"]')).toBe(
      'Someone booked Vega for this time a moment ago. Pick another time or room.',
    );
    expect(document.activeElement).toBe(el.querySelector('[data-testid="dialog-error"]'));
    expect(el.querySelector('[data-testid="dialog-error"]')?.getAttribute('role')).toBeNull();
    expect(button('Confirm booking')).toBeUndefined();
    expect(el.querySelector<HTMLInputElement>('#booking-title')?.value).toBe('Kept');

    // Background refresh while the dialog stays open.
    availabilityRequest().flush([room('lyra')]);
    await render();
    expect(el.querySelector('dialog')).not.toBeNull();
    expect(texts('[data-testid="available-rooms"] h3')).toEqual(['Lyra']);

    button('Show available rooms')!.click();
    await render();
    await harness.fixture.whenStable();
    expect(el.querySelector('dialog')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('#results-heading'));
    expect(announce).not.toHaveBeenCalled();
  });

  it('UX-BK-08: user-overlap shows the server detail with View my bookings + Back to results', async () => {
    await open();
    await flushSearch([room('vega')]);
    await openDialogFor('Vega');
    button('Confirm booking')!.click();
    await render();
    http
      .expectOne(ApiPaths.bookings)
      .flush(problem(409, 'booking.user-overlap', 'You already have a booking at this time'), {
        status: 409,
        statusText: 'Conflict',
      });
    await render();
    expect(text('[data-testid="dialog-error-heading"]')).toBe('You already have a booking at this time');
    expect(button('Back to results')).toBeDefined();
    expect(button('Confirm booking')).toBeUndefined();
    expect(Array.from(el.querySelectorAll('dialog a')).map((a) => a.textContent?.trim())).toEqual(['View my bookings']);
  });

  it('UX-BK-08: 5xx → "Try again" replaces Confirm and resubmits', async () => {
    await open();
    await flushSearch([room('vega')]);
    await openDialogFor('Vega');
    button('Confirm booking')!.click();
    await render();
    http.expectOne(ApiPaths.bookings).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
    expect(text('[data-testid="dialog-error-heading"]')).toBe('Booking failed');
    button('Try again')!.click();
    await render();
    http.expectOne(ApiPaths.bookings).flush(booking({ bookingId: 'b-4', startUtc: '2026-12-01T09:30:00Z', endUtc: '2026-12-01T10:30:00Z' }));
    await render();
    availabilityRequest().flush([]);
    await render();
    expect(text('#booking-notice-heading')).toBe('Booked: Vega');
  });

  it('UX-BK-09: Esc / Back close and return focus to the trigger; ignored while submitting', async () => {
    await open();
    await flushSearch([room('lyra'), room('vega')]);
    const dialog = await openDialogFor('Vega');
    dialog.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await render();
    await harness.fixture.whenStable();
    expect(el.querySelector('dialog')).toBeNull();
    expect(document.activeElement).toBe(button('Book Vega'));

    await openDialogFor('Lyra');
    button('Back to results')!.click();
    await render();
    await harness.fixture.whenStable();
    expect(document.activeElement).toBe(button('Book Lyra'));

    const again = await openDialogFor('Lyra');
    button('Confirm booking')!.click();
    await render();
    again.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    el.querySelector<HTMLButtonElement>('dialog button[aria-label="Close"]')!.click();
    button('Back to results')!.click();
    await render();
    expect(el.querySelector('dialog')).not.toBeNull();
    expect(button('Back to results')?.getAttribute('aria-disabled')).toBe('true');
    http.expectOne(ApiPaths.bookings).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await render();
  });
});
