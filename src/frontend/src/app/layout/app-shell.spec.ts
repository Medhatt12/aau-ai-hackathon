import { HttpTestingController } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, Me } from '../contracts/rest-spacepulse-api-v1';
import { AuthService } from '../core/auth/auth.service';
import { SimulationIndicator } from '../core/simulation/simulation-indicator';
import { FakeHub } from '../testing/fake-hub';
import { EMMA, FELIX, flushTimers, settle, testProviders } from '../testing/test-helpers';
import { AppShell } from './app-shell';

describe('AppShell', () => {
  let fixture: ComponentFixture<AppShell>;
  let http: HttpTestingController;
  let auth: AuthService;
  let el: HTMLElement;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => {
    fixture?.destroy();
    http.verify();
  });

  async function renderAs(user: Me): Promise<void> {
    const restore = auth.ensureSession();
    http.expectOne(ApiPaths.me).flush(user);
    await restore;
    fixture = TestBed.createComponent(AppShell);
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    flushTimers(http);
  }

  /** Visible label per link; the bookings link carries both the long and the < 400 px short label (shell v1.4). */
  function navLinks(): string[] {
    return Array.from(el.querySelectorAll('nav[aria-label="Main"] a')).map((a) => {
      const long = a.querySelector('[data-testid="nav-bookings-long"]');
      return (long ?? a).textContent?.trim() ?? '';
    });
  }

  function userBlock(): string {
    return (el.querySelector('[data-testid="user-block"]')?.textContent ?? '').replace(/\s+/g, ' ').trim();
  }

  it('Employee (Emma): shows "Emma · Employee", Rooms + My bookings + Live, no Devices link', async () => {
    await renderAs(EMMA);
    expect(userBlock()).toMatch(/^Emma\b.*·\s*Employee$/);
    expect(el.querySelector('[data-testid="user-block"] span.font-semibold')?.textContent).toBe('Emma');
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Employee');
    expect(navLinks()).toEqual(['Rooms', 'My bookings', 'Live']);
    expect(el.querySelector('a[href="/bookings"]')).not.toBeNull();
    expect(el.querySelector('a[href="/live"]')).not.toBeNull();
    expect(el.querySelector('a[href="/admin/devices"]')).toBeNull();
  });

  it('UX-SH-19 (shell v1.4): bookings link reads "Bookings" below 400 px via display:none spans (name = visible text)', async () => {
    await renderAs(EMMA);
    const link = el.querySelector('a[href="/bookings"]')!;
    const long = link.querySelector('[data-testid="nav-bookings-long"]');
    const short = link.querySelector('[data-testid="nav-bookings-short"]');
    expect(long?.textContent).toBe('My bookings');
    expect(long?.classList).toContain('max-[400px]:hidden');
    expect(short?.textContent).toBe('Bookings');
    expect(short?.classList).toContain('min-[400px]:hidden');
  });

  it('DEF-ITER04-01: long/short bookings labels use complementary breakpoints at the same 400 px boundary', async () => {
    // jsdom cannot evaluate media queries, so assert the class pairing instead. In Tailwind 4,
    // `max-[N]` compiles to `(width < N)` and `min-[N]` to `(width >= N)`; using the same N on both
    // spans guarantees exactly one label is display:none at every width (incl. exactly 399 px).
    await renderAs(EMMA);
    const link = el.querySelector('a[href="/bookings"]')!;
    const long = link.querySelector('[data-testid="nav-bookings-long"]')!;
    const short = link.querySelector('[data-testid="nav-bookings-short"]')!;
    const bp = (node: Element, kind: 'max' | 'min'): string[] =>
      Array.from(node.classList)
        .map((c) => new RegExp(`^${kind}-\\[(\\d+)px\\]:hidden$`).exec(c)?.[1])
        .filter((v): v is string => v !== undefined);
    expect(bp(long, 'max')).toEqual(['400']);
    expect(bp(long, 'min')).toEqual([]);
    expect(bp(short, 'min')).toEqual(['400']);
    expect(bp(short, 'max')).toEqual([]);
    // No other display utility on either span that could re-show it.
    for (const node of [long, short]) {
      expect(Array.from(node.classList).filter((c) => /(^|:)(hidden|inline|block|flex)$/.test(c))).toHaveLength(1);
    }
    expect(long?.getAttribute('aria-hidden')).toBeNull();
    expect(short?.getAttribute('aria-hidden')).toBeNull();
  });

  it('starts the app-wide hub connection once and stops it when the shell is destroyed (sign-out / 401 flow)', async () => {
    await renderAs(EMMA);
    await settle();
    const hub = TestBed.inject(FakeHub);
    expect(hub.connections).toHaveLength(1);
    expect(hub.current.startCalls).toBe(1);
    fixture.destroy();
    expect(hub.current.stopCalls).toBe(1);
  });

  it('Facility manager (Felix): nav is Rooms · My bookings · Live · Devices · Sustainability (shell v1.5)', async () => {
    await renderAs(FELIX);
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Facility manager');
    expect(navLinks()).toEqual(['Rooms', 'My bookings', 'Live', 'Devices', 'Sustainability']);
    expect(el.querySelector('a[href="/admin/devices"]')).not.toBeNull();
    expect(el.querySelector('a[href="/sustainability"]')?.textContent?.trim()).toBe('Sustainability');
    const list = el.querySelector('[data-testid="nav-list"]');
    // v1.5 (UX-DEC-ITER04-5): the FM list may wrap; each link stays on one line (never truncated).
    expect(list?.classList).toContain('flex-wrap');
    expect(list?.classList).toContain('gap-x-6');
    expect(list?.classList).toContain('max-[359px]:gap-x-4');
    expect(list?.classList).not.toContain('whitespace-nowrap');
    for (const link of Array.from(el.querySelectorAll('nav[aria-label="Main"] a'))) {
      expect(link.classList).toContain('whitespace-nowrap');
      expect(link.classList).not.toContain('truncate');
    }
    expect(el.querySelector('[data-testid="nav-row"]')?.classList).not.toContain('flex-wrap');
    // Single-row header only from xl (1280 px).
    expect(el.querySelector('header > div')?.classList).toContain('xl:flex-nowrap');
    expect(el.querySelector('[data-testid="nav-row"]')?.classList).toContain('xl:order-2');
  });

  it('US-023-AC1 / UX-SH-21: Employee has no Sustainability link', async () => {
    await renderAs(EMMA);
    expect(el.querySelector('a[href="/sustainability"]')).toBeNull();
    expect(navLinks()).not.toContain('Sustainability');
  });

  it('UX-08 / UX-BK-17: role never truncated, name truncates first, Sign out icon-only below sm named "Sign out"', async () => {
    await renderAs(FELIX);
    const name = el.querySelector('[data-testid="user-block"] span.font-semibold');
    const role = el.querySelector('[data-testid="user-block"] span.text-text-muted');
    expect(name?.classList).toContain('truncate');
    expect(role?.classList).not.toContain('truncate');
    expect(role?.classList).toContain('whitespace-nowrap');
    expect(role?.classList).toContain('shrink-0');

    const signOut = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Sign out'));
    expect(signOut?.classList).toContain('whitespace-nowrap');
    expect(signOut?.classList).toContain('min-w-11');
    expect(signOut?.classList).toContain('min-h-11');
    const label = signOut?.querySelector('[data-testid="sign-out-label"]');
    expect(label?.textContent?.trim()).toBe('Sign out'); // accessible name stays "Sign out"
    expect(label?.classList).toContain('max-sm:sr-only');

    expect(el.querySelector('header a.text-xl')?.classList).toContain('max-[359px]:text-lg');
  });

  it('below sm the simulation pill sits in a right-aligned strip at the top of main, not in the nav row', async () => {
    TestBed.inject(SimulationIndicator).register(signal(true));
    await renderAs(FELIX);

    expect(el.querySelector('[data-testid="nav-row"] [data-testid="simulation-pill"]')).toBeNull();
    const narrow = el.querySelector('main [data-testid="simulation-pill-narrow"]');
    expect(narrow?.querySelector('[data-testid="simulation-pill"]')).not.toBeNull();
    expect(narrow?.classList).toContain('justify-end');
    expect(narrow?.classList).toContain('sm:hidden');
    expect(narrow?.classList).toContain('mb-2');
    const wide = el.querySelector('[data-testid="simulation-pill-wide"]');
    expect(el.querySelector('header')?.contains(wide)).toBe(true);
    expect(wide?.classList).toContain('hidden');
    expect(wide?.classList).toContain('sm:inline-flex');
  });

  it('DEF-004: the compact pill keeps its accessible text', async () => {
    TestBed.inject(SimulationIndicator).register(signal(true));
    await renderAs(FELIX);

    const pill = el.querySelector('main [data-testid="simulation-pill"]');
    expect(pill?.classList).toContain('max-[359px]:px-1.5');
    expect(pill?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Simulation active');
    const compact = pill?.querySelector('[data-testid="simulation-pill-compact"]');
    expect(compact?.textContent).toBe('');
    expect(compact?.getAttribute('aria-hidden')).toBe('true');
    const label = pill?.querySelector('[data-testid="simulation-pill-label"]');
    expect(label?.textContent?.trim()).toBe('Simulation active');
    expect(label?.getAttribute('aria-hidden')).toBeNull();
  });

  it('no simulation pill strip when nothing simulated is in view', async () => {
    await renderAs(EMMA);
    expect(el.querySelector('[data-testid="simulation-pill-narrow"]')).toBeNull();
  });

  it('Sign out stops the hub and calls AuthService.logout', async () => {
    await renderAs(EMMA);
    await settle();
    const logout = vi.spyOn(auth, 'logout').mockResolvedValue();
    const button = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Sign out'));
    expect(button).toBeDefined();

    button?.click();
    await settle();

    expect(logout).toHaveBeenCalledTimes(1);
    expect(TestBed.inject(FakeHub).current.stopCalls).toBe(1);
  });
});
