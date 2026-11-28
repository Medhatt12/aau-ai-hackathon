import { HttpTestingController } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, Me } from '../contracts/rest-spacepulse-api-v1';
import { AuthService } from '../core/auth/auth.service';
import { SimulationIndicator } from '../core/simulation/simulation-indicator';
import { EMMA, FELIX, settle, testProviders } from '../testing/test-helpers';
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
  }

  function navLinks(): string[] {
    return Array.from(el.querySelectorAll('nav[aria-label="Main"] a')).map((a) => a.textContent?.trim() ?? '');
  }

  function userBlock(): string {
    return (el.querySelector('[data-testid="user-block"]')?.textContent ?? '').replace(/\s+/g, ' ').trim();
  }

  it('Employee (Emma): shows "Emma · Employee", Rooms + My bookings, no Devices link', async () => {
    await renderAs(EMMA);
    expect(userBlock()).toMatch(/^Emma\b.*·\s*Employee$/);
    expect(el.querySelector('[data-testid="user-block"] span.font-semibold')?.textContent).toBe('Emma');
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Employee');
    expect(navLinks()).toEqual(['Rooms', 'My bookings']);
    expect(el.querySelector('a[href="/bookings"]')).not.toBeNull();
    expect(el.querySelector('a[href="/admin/devices"]')).toBeNull();
  });

  it('Facility manager (Felix): nav is Rooms · My bookings · Devices on one line', async () => {
    await renderAs(FELIX);
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Facility manager');
    expect(navLinks()).toEqual(['Rooms', 'My bookings', 'Devices']);
    expect(el.querySelector('a[href="/admin/devices"]')).not.toBeNull();
    const list = el.querySelector('[data-testid="nav-list"]');
    expect(list?.classList).toContain('gap-6');
    expect(list?.classList).toContain('max-[359px]:gap-4');
    expect(list?.classList).toContain('whitespace-nowrap');
    expect(el.querySelector('[data-testid="nav-row"]')?.classList).not.toContain('flex-wrap');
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

  it('Sign out calls AuthService.logout', async () => {
    await renderAs(EMMA);
    const logout = vi.spyOn(auth, 'logout').mockResolvedValue();
    const button = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Sign out'));
    expect(button).toBeDefined();

    button?.click();
    await settle();

    expect(logout).toHaveBeenCalledTimes(1);
  });
});
