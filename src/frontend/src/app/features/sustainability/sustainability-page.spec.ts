import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { ApiPaths, Room, SustainabilityToday } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { EcoTimersService } from '../../core/settings/eco-timers.service';
import { SimulationIndicator } from '../../core/simulation/simulation-indicator';
import { ac2Sustainability, ac3Sustainability, DEFAULT_ECO_TIMERS, emptySustainability } from '../../testing/eco-fixtures';
import { EMMA, FELIX, flushTimers, ignoreHealthPings, problem, testProviders } from '../../testing/test-helpers';
import { SustainabilityPage } from './sustainability-page';
import { REFRESH_INTERVAL_MS } from './sustainability-view';

const NOW = new Date('2026-11-28T11:00:01Z'); // 12:00:01 Vienna

const ROOMS: Room[] = ['Atlas', 'Cygnus', 'Lyra', 'Nova', 'Orion', 'Polaris', 'Vega'].map((name) => ({
  roomId: name.toLowerCase(),
  name,
  capacity: 4,
  equipment: [],
}));

describe('SustainabilityPage (FT-02…06, US-023)', () => {
  let fixture: ComponentFixture<SustainabilityPage>;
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
    ignoreHealthPings(http);
    http.verify({ ignoreCancelled: true });
    vi.useRealTimers();
    setVisibility('visible');
  });

  function setVisibility(state: DocumentVisibilityState): void {
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => state });
  }

  async function render(): Promise<void> {
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
  }

  async function open(): Promise<void> {
    fixture = TestBed.createComponent(SustainabilityPage);
    el = fixture.nativeElement as HTMLElement;
    await render();
    http.expectOne(ApiPaths.rooms).flush(ROOMS);
  }

  async function respond(body: SustainabilityToday): Promise<void> {
    http.expectOne(ApiPaths.sustainabilityToday).flush(body);
    await render();
  }

  async function fail(status = 500): Promise<void> {
    http
      .expectOne(ApiPaths.sustainabilityToday)
      .flush(problem(status, status === 403 ? 'auth.forbidden' : 'server.error'), { status, statusText: 'Error' });
    await render();
  }

  const norm = (value: string | null | undefined): string => (value ?? '').replace(/\s+/g, ' ').trim();
  const text = (selector: string, root: ParentNode = el): string => norm(root.querySelector(selector)?.textContent);
  /** Label + sr-only ": " + value, as read by assistive technology (spec §11 AC string mapping). */
  const kpi = (id: string): string => {
    const tile = el.querySelector(`[data-testid="${id}"]`)!;
    return norm(`${tile.querySelector('p')?.textContent ?? ''}${tile.querySelector('[data-testid="kpi-value"]')?.textContent ?? ''}`);
  };
  const kpiValue = (id: string): string => text(`[data-testid="${id}"] [data-testid="kpi-value"]`);
  const kpiSecondary = (id: string): string => {
    const ps = el.querySelectorAll(`[data-testid="${id}"] > p`);
    return norm(ps[ps.length - 1]?.textContent);
  };
  const rows = (): string[][] =>
    Array.from(el.querySelectorAll('[data-testid="sus-row"]')).map((tr) =>
      Array.from(tr.querySelectorAll('th, td')).map((c) => norm(c.textContent)),
    );

  it('UX-ES-09/10/12 (AC3, AC4, AC5, AC6, AC9): loaded figures, labels, formula, assumptions, table, Atlas note', async () => {
    await open();
    await respond(ac3Sustainability());

    expect(text('h1')).toBe('Sustainability');
    expect(text('[data-testid="sus-header-line"]')).toBe('Today since 00:00 · As of 12:00:00 · updates every 30 s');
    expect(el.querySelector('[data-testid="sus-header-line"] time')?.getAttribute('datetime')).toBe('2026-11-28T11:00:00.123Z');
    expect(text('[data-testid="sus-simulated-notice"]')).toBe(
      'SIMULATED data — rooms and indicators are simulated; figures are estimates, not measurements.',
    );

    expect(kpi('kpi-energy')).toBe('Energy saved by Eco mode: Estimate: 1.25 kWh');
    expect(kpiValue('kpi-energy')).toBe('Estimate: 1.25 kWh');
    expect(kpiSecondary('kpi-energy')).toBe('From confirmed Eco time in 6 rooms');
    expect(kpiValue('kpi-co2e')).toBe('≈ 0.25 kg CO2e (Estimate)');
    expect(kpiSecondary('kpi-co2e')).toBe('Emission factor: 0.2 kg CO2e/kWh (configured assumption)');
    expect(kpi('kpi-eco-time')).toBe('Confirmed Eco time: 2.50 h');
    expect(kpiSecondary('kpi-eco-time')).toBe('Sum over 6 rooms');
    expect(kpi('kpi-room-hours')).toBe('Room-hours recovered: 2.25 h');
    expect(text('[data-testid="kpi-room-hours"]')).toContain('3 bookings released today');
    // SIMULATED badges on Eco time + room-hours only (estimates say "Estimate" instead, UX-DEC-ITER04-3).
    expect(text('[data-testid="kpi-eco-time"] [data-testid="evidence-badge"]')).toBe('SIMULATED');
    expect(text('[data-testid="kpi-room-hours"] [data-testid="evidence-badge"]')).toBe('SIMULATED');
    expect(el.querySelector('[data-testid="kpi-energy"] [data-testid="evidence-badge"]')).toBeNull();
    expect(el.querySelector('[data-testid="kpi-co2e"] [data-testid="evidence-badge"]')).toBeNull();
    expect(el.querySelector('[data-testid="sus-empty-note"]')).toBeNull();

    // AC2: formula and assumptions visible without interaction (no disclosure).
    const calc = el.querySelector('[data-testid="sus-calculation"]')!;
    expect(calc.querySelector('details, [aria-expanded], button')).toBeNull();
    expect(calc.textContent).toContain('kWh_est = Σ rooms (Eco hours × room power delta kW)');
    expect(calc.textContent).toContain('CO2e_est = kWh_est × emission factor');
    expect(norm(calc.textContent)).toContain('Only confirmed Eco time is counted');
    expect(Array.from(el.querySelectorAll('[data-testid="sus-assumptions"] li')).map((li) => norm(li.textContent))).toEqual([
      'Period: Today since 00:00 (Europe/Vienna)',
      'Power delta: 0.5 kW per room (configured assumption)',
      'Emission factor: 0.2 kg CO2e/kWh (configured assumption)',
      'Eco timers: Eco after 1 min vacant · Eco re-switch ≥ 1 min (demo setting)',
      'Room-hours recovered: original booking end − release time, for bookings auto-released or released early today',
    ]);

    // Heading order h1 → h2 → h3; table semantics.
    expect(Array.from(el.querySelectorAll('h1, h2, h3')).map((h) => `${h.tagName}:${norm(h.textContent)}`).slice(0, 5)).toEqual([
      'H1:Sustainability',
      "H2:Today's figures",
      'H2:How the estimate is calculated',
      'H3:Assumptions',
      'H2:Rooms with a simulated indicator (6)',
    ]);
    const table = el.querySelector('[data-testid="sus-table"]')!;
    expect(text('caption', table)).toBe('Confirmed Eco time and estimated energy per room, today');
    expect(Array.from(table.querySelectorAll('thead th')).map((th) => `${th.getAttribute('scope')}:${norm(th.textContent)}`)).toEqual([
      'col:Room',
      'col:Mode now',
      'col:Confirmed Eco time (h)',
      'col:Power delta (kW)',
      'col:Estimate (kWh)',
    ]);
    expect(rows()).toEqual([
      ['Cygnus', 'Eco (confirmed)', '0.50', '0.5', '0.25'],
      ['Lyra', 'Comfort (confirmed)', '1.00', '0.5', '0.50'],
      ['Nova', 'Comfort (pending)', '0.50', '0.5', '0.25'],
      ['Orion', 'Comfort (confirmed)', '0.50', '0.5', '0.25'],
      ['Polaris', 'Comfort — Unconfirmed (device offline)', '0.00', '0.5', '0.00'],
      ['Vega', 'Eco — Unconfirmed (no acknowledgement)', '0.00', '0.5', '0.00'],
    ]);
    expect(table.querySelectorAll('tbody th[scope="row"]')).toHaveLength(6);
    expect(Array.from(table.querySelectorAll('tfoot th, tfoot td')).map((c) => norm(c.textContent))).toEqual([
      'Total (6 rooms)',
      '',
      '2.50',
      '',
      '1.25',
    ]);
    expect(table.querySelector('[data-testid="evidence-badge"]')).toBeNull(); // banner covers evidence
    expect(text('[data-testid="sus-cards-total"]')).toBe('Total (6 rooms): 2.50 h · Estimate 1.25 kWh');
    expect(el.querySelectorAll('[data-testid="sus-cards"] li h3')).toHaveLength(6);
    expect(Array.from(el.querySelectorAll('[data-testid="sus-no-indicator"]')).map((p) => norm(p.textContent))).toEqual([
      'Atlas: no sensor — never switched to Eco',
    ]);

    // AC6: forbidden wording; only Refresh is interactive.
    const all = el.textContent ?? '';
    for (const word of [/measured\b/i, /\bactual/i, /€/, /saved €/i, /%/, /real savings/i, /NaN/]) {
      expect(all.replace('not measurements', '')).not.toMatch(word);
    }
    expect(Array.from(el.querySelectorAll('button, a, [tabindex]:not(h1)')).map((b) => norm(b.textContent))).toEqual(['Refresh']);
    expect(TestBed.inject(SimulationIndicator).active()).toBe(true);
    expect(TestBed.inject(EcoTimersService).timers()?.ecoVacantDelaySeconds).toBe(60);
  });

  it('UX-ES-10 (AC2): 10.00 h × 0.5 kW → "Estimate: 5.00 kWh" from an unrounded 5.0; 1.0 kW → 10.00 kWh', async () => {
    await open();
    await respond(ac2Sustainability(0.5));
    expect(kpiValue('kpi-energy')).toBe('Estimate: 5.00 kWh');
    expect(kpi('kpi-eco-time')).toBe('Confirmed Eco time: 10.00 h');
    expect(kpiValue('kpi-co2e')).toBe('≈ 1.00 kg CO2e (Estimate)');

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await respond(ac2Sustainability(1.0));
    expect(kpiValue('kpi-energy')).toBe('Estimate: 10.00 kWh');
    expect(text('[data-testid="sus-assumptions"]')).toContain('Power delta: 1 kW per room (configured assumption)');
  });

  it('mixed per-room power delta ⇒ range assumption; defaults ⇒ timers without "(demo setting)"', async () => {
    await open();
    const base = ac3Sustainability({ ecoTimers: DEFAULT_ECO_TIMERS });
    await respond({ ...base, rooms: base.rooms.map((r, i) => (i === 0 ? { ...r, powerDeltaKw: 1 } : r)) });
    const lines = Array.from(el.querySelectorAll('[data-testid="sus-assumptions"] li')).map((li) => norm(li.textContent));
    expect(lines).toContain('Power delta: 0.5–1 kW per room (configured assumption; see table)');
    expect(lines).toContain('Eco timers: Eco after 10 min vacant · Eco re-switch ≥ 5 min');
  });

  it('UX-ES-11 (AC7): empty state — zeros with labels and the note; never blank / NaN / —', async () => {
    await open();
    await respond(emptySustainability());
    expect(kpiValue('kpi-energy')).toBe('Estimate: 0.00 kWh');
    expect(kpiValue('kpi-co2e')).toBe('≈ 0.00 kg CO2e (Estimate)');
    expect(kpi('kpi-eco-time')).toBe('Confirmed Eco time: 0.00 h');
    expect(kpi('kpi-room-hours')).toBe('Room-hours recovered: 0.00 h');
    expect(text('[data-testid="kpi-room-hours"]')).toContain('0 bookings released today');
    expect(text('[data-testid="sus-empty-note"]')).toBe(
      'No confirmed Eco time yet today. Rooms switch to Eco after 1 min vacant with no booking in progress or starting soon.',
    );
    expect(rows()).toHaveLength(6);
    expect(rows().every((r) => r[2] === '0.00' && r[4] === '0.00')).toBe(true);
    expect(el.querySelector('[data-testid="sus-kpis"]')?.textContent).not.toMatch(/NaN|—|Not available/);
  });

  it('missing value ⇒ "Not available" with its explanation, never 0; other tiles unaffected', async () => {
    await open();
    const data = { ...ac3Sustainability(), emissionFactorKgPerKwh: null, ecoHours: null } as unknown as SustainabilityToday;
    await respond(data);
    expect(kpiValue('kpi-co2e')).toBe('Not available');
    expect(kpiSecondary('kpi-co2e')).toBe('No emission factor configured.');
    expect(kpiValue('kpi-eco-time')).toBe('Not available');
    expect(kpiSecondary('kpi-eco-time')).toBe('Figure not available.');
    expect(kpiValue('kpi-energy')).toBe('Estimate: 1.25 kWh');
    expect(el.querySelector('[data-testid="sus-empty-note"]')).toBeNull();
    expect(text('[data-testid="sus-calculation"]')).not.toContain('CO2e_est');
    expect(text('[data-testid="sus-assumptions"]')).not.toContain('Emission factor');
  });

  it('UX-I4-02: mobile cards total — "Not available" without a unit (no "Not available h" / "Not available kWh")', async () => {
    await open();
    await respond({ ...ac3Sustainability(), ecoHours: null } as unknown as SustainabilityToday);
    expect(text('[data-testid="sus-cards-total"]')).toBe('Total (6 rooms): Not available · Estimate 1.25 kWh');

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await respond({ ...ac3Sustainability(), estimatedKwh: null } as unknown as SustainabilityToday);
    expect(text('[data-testid="sus-cards-total"]')).toBe('Total (6 rooms): 2.50 h · Estimate Not available');
    expect(text('[data-testid="sus-cards-total"]')).not.toMatch(/Not available (h|kWh)/);
  });

  it('UX-I4-05: no top-level evidenceClasses ⇒ SIMULATED badges from the per-room evidenceClass', async () => {
    await open();
    await respond({ ...ac3Sustainability(), evidenceClasses: [] } as unknown as SustainabilityToday);
    expect(text('[data-testid="kpi-eco-time"] [data-testid="evidence-badge"]')).toBe('SIMULATED');
    expect(text('[data-testid="kpi-room-hours"] [data-testid="evidence-badge"]')).toBe('SIMULATED');
  });

  it('UX-ES-14: loading skeleton (aria-busy, no zeros); load error → alert + Try again (role=alert only after retry)', async () => {
    await open();
    expect(text('h1')).toBe('Sustainability');
    expect(el.querySelector('[data-testid="sus-simulated-notice"]')).not.toBeNull();
    await vi.advanceTimersByTimeAsync(300);
    await render();
    expect(el.querySelector('[data-testid="sus-loading"]')?.getAttribute('aria-busy')).toBe('true');
    expect(text('[data-testid="sus-loading"] .sr-only')).toBe('Loading sustainability figures…');
    expect(el.textContent).not.toMatch(/0\.00/);

    await fail();
    expect(text('[data-testid="page-alert-message"]')).toBe("Sustainability figures couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(el.querySelector('[data-testid="sus-kpis"]')).toBeNull();
    expect(el.querySelector('[data-testid="sus-table"]')).toBeNull();
    expect(el.textContent).not.toMatch(/0\.00/);

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await fail();
    expect(norm(el.querySelector('[role="alert"]')?.textContent)).toBe("Sustainability figures couldn't be loaded.");

    el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button')!.click();
    await render();
    await respond(ac3Sustainability());
    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
    expect(kpiValue('kpi-energy')).toBe('Estimate: 1.25 kWh');
  });

  it('UX-ES-08 (AC1): API 403 on load ⇒ Not permitted view in place, polling stops', async () => {
    await open();
    await fail(403);
    expect(el.querySelector('[data-testid="not-permitted"]')).not.toBeNull();
    expect(text('h1')).toBe('Not permitted');
    expect(el.querySelector('[data-testid="sus-kpis"]')).toBeNull();
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS * 2);
    http.expectNone(ApiPaths.sustainabilityToday);
  });

  it('API 403 on a later refresh ⇒ Not permitted view', async () => {
    await open();
    await respond(ac3Sustainability());
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await fail(403);
    expect(el.querySelector('[data-testid="not-permitted"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="sus-kpis"]')).toBeNull();
  });

  it('UX-ES-13 (AC8): auto-refresh every 30 s — "As of" updates silently; hidden tab pauses; visible again → immediate', async () => {
    await open();
    await respond(ac3Sustainability());
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS - 1_000);
    http.expectNone(ApiPaths.sustainabilityToday);
    await vi.advanceTimersByTimeAsync(1_000);
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:00:30.400Z', ecoHours: 2.6 }));
    expect(text('[data-testid="sus-header-line"]')).toBe('Today since 00:00 · As of 12:00:30 · updates every 30 s');
    expect(kpi('kpi-eco-time')).toBe('Confirmed Eco time: 2.60 h');
    expect(announce).not.toHaveBeenCalled(); // auto-refresh is silent
    expect(el.querySelector('[data-testid="sus-loading"]')).toBeNull(); // no skeleton on refresh

    setVisibility('hidden');
    document.dispatchEvent(new Event('visibilitychange'));
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS * 2);
    http.expectNone(ApiPaths.sustainabilityToday);

    setVisibility('visible');
    document.dispatchEvent(new Event('visibilitychange'));
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:01:31Z' }));
    expect(text('[data-testid="sus-header-line"]')).toContain('As of 12:01:31');
  });

  it('manual Refresh: "Refreshing…" + aria-busy, no double request, success announced once', async () => {
    await open();
    await respond(ac3Sustainability());
    const button = el.querySelector<HTMLButtonElement>('[data-testid="sus-refresh"]')!;
    expect(norm(button.textContent)).toBe('Refresh');
    button.click();
    await render();
    expect(norm(button.textContent)).toBe('Refreshing…');
    expect(button.getAttribute('aria-busy')).toBe('true');
    button.click();
    await render();
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:00:05Z' })); // expectOne ⇒ exactly one request
    expect(norm(button.textContent)).toBe('Refresh');
    expect(button.getAttribute('aria-busy')).toBeNull();
    expect(announce).toHaveBeenCalledTimes(1);
    expect(announce).toHaveBeenCalledWith('Figures updated as of 12:00:05.');
  });

  it('UX-ES-14: refresh failure keeps the figures + old "As of", notice + Try again, announced once per streak; recovery removes it', async () => {
    await open();
    await respond(ac3Sustainability());
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await fail();
    const notice = (): string => text('[data-testid="sus-refresh-error"]');
    expect(notice()).toBe("Couldn't refresh the figures. Showing figures as of 12:00:00. Try again");
    expect(kpiValue('kpi-energy')).toBe('Estimate: 1.25 kWh');
    expect(text('[data-testid="sus-header-line"]')).toContain('As of 12:00:00');
    expect(announce).toHaveBeenCalledWith("Couldn't refresh the figures. Showing figures as of 12:00:00.");

    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await fail();
    expect(announce).toHaveBeenCalledTimes(1); // once per failure streak

    el.querySelector<HTMLButtonElement>('[data-testid="sus-refresh-error"] button')!.click();
    await render();
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:01:05Z' }));
    expect(el.querySelector('[data-testid="sus-refresh-error"]')).toBeNull();
    expect(text('[data-testid="sus-header-line"]')).toContain('As of 12:01:05');
    expect(announce).toHaveBeenLastCalledWith('Figures updated as of 12:01:05.');
  });

  it('UX-I4-03: notice removal moves focus to the h1 only when focus is inside the notice at that moment', async () => {
    await open();
    await respond(ac3Sustainability());
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await fail();

    // Focus was in the notice, then the user moved elsewhere (outside the page, e.g. the shell nav — no focusin on
    // the page host) ⇒ a later auto-refresh must not steal focus.
    el.querySelector<HTMLButtonElement>('[data-testid="sus-refresh-error"] button')!.focus();
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    outside.focus();
    expect(document.activeElement).toBe(outside);
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:01:00Z' }));
    expect(el.querySelector('[data-testid="sus-refresh-error"]')).toBeNull();
    expect(document.activeElement).toBe(outside);
    outside.remove();

    // Focus currently inside the notice when it disappears ⇒ focus moves to the h1.
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await fail();
    const tryAgain = el.querySelector<HTMLButtonElement>('[data-testid="sus-refresh-error"] button')!;
    tryAgain.focus();
    expect(document.activeElement).toBe(tryAgain);
    await vi.advanceTimersByTimeAsync(REFRESH_INTERVAL_MS);
    await respond(ac3Sustainability({ asOfUtc: '2026-11-28T11:02:00Z' }));
    expect(el.querySelector('[data-testid="sus-refresh-error"]')).toBeNull();
    expect(document.activeElement).toBe(el.querySelector('h1'));
  });

  it('R1 failure ⇒ no Atlas note, figures unaffected', async () => {
    fixture = TestBed.createComponent(SustainabilityPage);
    el = fixture.nativeElement as HTMLElement;
    await render();
    http.expectOne(ApiPaths.rooms).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await respond(ac3Sustainability());
    expect(el.querySelector('[data-testid="sus-no-indicator"]')).toBeNull();
    expect(rows()).toHaveLength(6);
  });
});

describe('/sustainability route (US-023-AC1, UX-SH-21)', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders(routes) });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    ignoreHealthPings(http);
  });

  async function navigateAs(url: string, respondToMe: (request: TestRequest) => void): Promise<RouterTestingHarness> {
    const harness = await RouterTestingHarness.create();
    const navigation = harness.navigateByUrl(url);
    let pending: TestRequest[] = [];
    for (let i = 0; i < 50 && pending.length === 0; i++) {
      await new Promise((resolve) => setTimeout(resolve, 0));
      pending = http.match(ApiPaths.me);
    }
    respondToMe(pending[0]);
    await navigation;
    harness.detectChanges();
    flushTimers(http);
    return harness;
  }

  it('Employee typing the URL → Not permitted in place (no redirect, no E1 call), h1 focused', async () => {
    const harness = await navigateAs('/sustainability', (me) => me.flush(EMMA));
    await harness.fixture.whenStable();
    expect(TestBed.inject(Router).url).toBe('/sustainability');
    const root = harness.routeNativeElement as HTMLElement;
    expect(root.querySelector('[data-testid="not-permitted"]')).not.toBeNull();
    expect(root.textContent).toContain("Facility manager access needed. You're signed in as Emma (Employee).");
    expect(document.activeElement?.textContent?.trim()).toBe('Not permitted');
    expect(document.title).toBe('Sustainability — SpacePulse');
    http.expectNone(ApiPaths.sustainabilityToday);
  });

  it('FacilityManager → dashboard (E1 requested), title "Sustainability — SpacePulse"', async () => {
    const harness = await navigateAs('/sustainability', (me) => me.flush(FELIX));
    await harness.fixture.whenStable();
    const root = harness.routeNativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('Sustainability');
    expect(document.title).toBe('Sustainability — SpacePulse');
    expect(http.match(ApiPaths.sustainabilityToday)).toHaveLength(1);
  });

  it('signed-out deep link → /sign-in?returnUrl=%2Fsustainability', async () => {
    await navigateAs('/sustainability', (me) => me.flush(null, { status: 401, statusText: 'Unauthorized' }));
    expect(TestBed.inject(Router).url).toBe('/sign-in?returnUrl=%2Fsustainability');
  });
});
