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

  it('Employee (Emma): shows "Emma · Employee" and no Devices link', async () => {
    await renderAs(EMMA);
    expect(userBlock()).toMatch(/^Emma\b.*·\s*Employee$/);
    expect(el.querySelector('[data-testid="user-block"] span.font-semibold')?.textContent).toBe('Emma');
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Employee');
    expect(navLinks()).toEqual(['Rooms']);
    expect(el.querySelector('a[href="/admin/devices"]')).toBeNull();
  });

  it('Facility manager (Felix): shows the Devices link', async () => {
    await renderAs(FELIX);
    expect(el.querySelector('[data-testid="user-block"] span.text-text-muted')?.textContent).toBe('Facility manager');
    expect(navLinks()).toEqual(['Rooms', 'Devices']);
    expect(el.querySelector('a[href="/admin/devices"]')).not.toBeNull();
  });

  it('Sign out never wraps; below sm the simulation pill sits right-aligned in the nav row (UX-02)', async () => {
    TestBed.inject(SimulationIndicator).register(signal(true));
    await renderAs(FELIX);

    const signOut = Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Sign out'));
    expect(signOut?.classList).toContain('whitespace-nowrap');

    const navRow = el.querySelector('[data-testid="nav-row"]');
    const narrow = navRow?.querySelector('[data-testid="simulation-pill-narrow"]');
    expect(narrow?.querySelector('[data-testid="simulation-pill"]')).not.toBeNull();
    expect(narrow?.classList).toContain('ml-auto');
    expect(narrow?.classList).toContain('sm:hidden');
    // The first-row copy is hidden below sm, so row 1 holds only brand + user + Sign out.
    const wide = el.querySelector('[data-testid="simulation-pill-wide"]');
    expect(wide).not.toBeNull();
    expect(navRow?.contains(wide)).toBe(false);
    expect(wide?.classList).toContain('hidden');
    expect(wide?.classList).toContain('sm:inline-flex');
  });

  it('DEF-004: below 360 px the nav row can shrink and the pill is compact but keeps its accessible text', async () => {
    TestBed.inject(SimulationIndicator).register(signal(true));
    await renderAs(FELIX);

    const navRow = el.querySelector('[data-testid="nav-row"]');
    expect(navRow?.classList).toContain('min-w-0');
    expect(navRow?.classList).toContain('max-[359px]:gap-2');
    expect(navRow?.classList).not.toContain('flex-wrap');
    expect(el.querySelector('nav[aria-label="Main"]')?.classList).toContain('min-w-0');
    expect(el.querySelector('[data-testid="nav-list"]')?.classList).toContain('max-[359px]:gap-4');

    const pill = navRow?.querySelector('[data-testid="simulation-pill"]');
    expect(pill?.classList).toContain('max-[359px]:px-1.5');
    expect(pill?.classList).toContain('max-[359px]:gap-0.5');
    // Short visible text comes from CSS generated content on an aria-hidden node (no DOM text),
    // so textContent and the accessible name both stay exactly "Simulation active".
    expect(pill?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Simulation active');
    const compact = pill?.querySelector('[data-testid="simulation-pill-compact"]');
    expect(compact?.textContent).toBe('');
    expect(compact?.getAttribute('aria-hidden')).toBe('true');
    expect(compact?.classList).toContain("max-[359px]:before:content-['Simulated']");
    // Full text stays in the accessibility tree (visually hidden only below 360 px).
    const label = pill?.querySelector('[data-testid="simulation-pill-label"]');
    expect(label?.textContent?.trim()).toBe('Simulation active');
    expect(label?.getAttribute('aria-hidden')).toBeNull();
    expect(label?.classList).toContain('max-[359px]:sr-only');
    expect(label?.classList).not.toContain('hidden');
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
