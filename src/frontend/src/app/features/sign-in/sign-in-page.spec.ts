import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { AuthService } from '../../core/auth/auth.service';
import { EMMA, problem, settle, testProviders } from '../../testing/test-helpers';
import { SignInPage } from './sign-in-page';

describe('SignInPage', () => {
  let fixture: ComponentFixture<SignInPage>;
  let http: HttpTestingController;
  let el: HTMLElement;

  async function render(): Promise<void> {
    fixture = TestBed.createComponent(SignInPage);
    el = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();
  }

  function input(id: string): HTMLInputElement {
    const found = el.querySelector<HTMLInputElement>(`#${id}`);
    if (!found) throw new Error(`#${id} missing`);
    return found;
  }

  function type(id: string, value: string): void {
    const field = input(id);
    field.value = value;
    field.dispatchEvent(new Event('input'));
  }

  function submit(): void {
    el.querySelector('form')?.dispatchEvent(new Event('submit'));
  }

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('focuses the Email field on load', async () => {
    await render();
    expect(document.activeElement).toBe(input('email'));
  });

  it('wrong credentials show exactly "Invalid sign-in", focus the summary, mark no field invalid, keep inputs', async () => {
    await render();
    type('email', 'emma@spacepulse.local');
    type('password', 'wrong-password');
    submit();
    await fixture.whenStable();
    expect(el.querySelector('button[type="submit"]')?.textContent?.trim()).toBe('Signing in…');

    http
      .expectOne(ApiPaths.login)
      .flush(problem(401, 'auth.invalid-credentials', 'Invalid sign-in'), { status: 401, statusText: 'Unauthorized' });
    await settle();
    await fixture.whenStable();

    const summary = el.querySelector<HTMLElement>('[data-testid="error-summary"]');
    expect(summary).not.toBeNull();
    expect(el.querySelector('[data-testid="error-summary-message"]')?.textContent?.trim()).toBe('Invalid sign-in');
    expect(summary?.querySelector('h2')?.textContent?.trim()).toBe('There is a problem');
    expect(document.activeElement).toBe(summary);
    expect(el.querySelectorAll('[aria-invalid]').length).toBe(0);
    expect(input('email').value).toBe('emma@spacepulse.local');
    expect(input('password').value).toBe('wrong-password');
    expect(TestBed.inject(AuthService).user()).toBeNull();
  });

  it('empty submit lists field errors with links and marks fields invalid (no API call)', async () => {
    await render();
    submit();
    await fixture.whenStable();

    const links = Array.from(el.querySelectorAll<HTMLAnchorElement>('[data-testid="error-summary"] a'));
    expect(links.map((a) => a.textContent?.trim())).toEqual(['Enter your email', 'Enter your password']);
    expect(input('email').getAttribute('aria-invalid')).toBe('true');
    expect(input('password').getAttribute('aria-invalid')).toBe('true');
    expect(document.activeElement).toBe(el.querySelector('[data-testid="error-summary"]'));

    links[1].click();
    expect(document.activeElement).toBe(input('password'));
    http.expectNone(ApiPaths.login);
  });

  it('429 with Retry-After shows the absolute local time', async () => {
    await render();
    type('email', 'emma@spacepulse.local');
    type('password', 'x');
    submit();
    http.expectOne(ApiPaths.login).flush(problem(429, 'auth.rate-limited'), {
      status: 429,
      statusText: 'Too Many Requests',
      headers: { 'Retry-After': '60' },
    });
    await settle();
    await fixture.whenStable();
    const text = el.querySelector('[data-testid="error-summary-message"]')?.textContent?.trim() ?? '';
    expect(text).toMatch(/^Too many sign-in attempts\. Try again after \d{2}:\d{2}\.$/);
  });

  it('success navigates to a permitted returnUrl or /rooms', async () => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl('/sign-in?returnUrl=%2Fadmin%2Fdevices');
    await render();
    const navigate = vi.spyOn(router, 'navigateByUrl');
    type('email', 'emma@spacepulse.local');
    type('password', 'correct');
    submit();
    http.expectOne(ApiPaths.login).flush(EMMA);
    await settle();
    // Emma (Employee) may not open /admin/devices → /rooms
    expect(navigate).toHaveBeenCalledWith('/rooms');
  });

  it('error summary is a labelled group described by the message (UX-01)', async () => {
    await render();
    type('email', 'emma@spacepulse.local');
    type('password', 'wrong-password');
    submit();
    http
      .expectOne(ApiPaths.login)
      .flush(problem(401, 'auth.invalid-credentials', 'Invalid sign-in'), { status: 401, statusText: 'Unauthorized' });
    await settle();
    await fixture.whenStable();

    const summary = el.querySelector<HTMLElement>('[data-testid="error-summary"]');
    expect(summary?.getAttribute('role')).toBe('group');
    expect(summary?.getAttribute('aria-labelledby')).toBe('error-summary-heading');
    const describedBy = summary?.getAttribute('aria-describedby') ?? '';
    expect(describedBy).toBe('error-summary-message');
    expect(el.querySelector(`#${describedBy}`)?.textContent?.trim()).toBe('Invalid sign-in');
    expect(el.querySelector('[role="alert"]')).toBeNull();
    expect(document.activeElement).toBe(summary);
  });

  it('error summary for field errors is described by the error list (UX-01)', async () => {
    await render();
    submit();
    await fixture.whenStable();

    const summary = el.querySelector<HTMLElement>('[data-testid="error-summary"]');
    expect(summary?.getAttribute('role')).toBe('group');
    const describedBy = summary?.getAttribute('aria-describedby') ?? '';
    expect(describedBy).toBe('error-summary-list');
    const list = el.querySelector(`#${describedBy}`);
    expect(list?.tagName).toBe('UL');
    expect(Array.from(list?.querySelectorAll('li') ?? []).map((li) => li.textContent?.trim())).toEqual([
      'Enter your email',
      'Enter your password',
    ]);
  });

  it('password toggle has visible "Show"/"Hide" plus hidden " password", no aria-label/aria-pressed (UX-05)', async () => {
    await render();
    const toggle = el.querySelector<HTMLButtonElement>('[data-testid="password-toggle"]');
    if (!toggle) throw new Error('toggle missing');
    const name = () => toggle.textContent?.replace(/\s+/g, ' ').trim();
    const visible = () =>
      Array.from(toggle.childNodes)
        .filter((n) => n.nodeType === Node.TEXT_NODE)
        .map((n) => n.textContent ?? '')
        .join('')
        .trim();

    expect(toggle.hasAttribute('aria-label')).toBe(false);
    expect(toggle.hasAttribute('aria-pressed')).toBe(false);
    expect(toggle.querySelector('.sr-only')?.textContent).toBe(' password');
    expect(name()).toBe('Show password');
    expect(visible()).toBe('Show');
    expect(input('password').type).toBe('password');

    toggle.click();
    await fixture.whenStable();
    expect(name()).toBe('Hide password');
    expect(visible()).toBe('Hide');
    expect(input('password').type).toBe('text');
    expect(toggle.hasAttribute('aria-pressed')).toBe(false);
  });

  it('shows and announces the sign-out notice', async () => {
    const auth = TestBed.inject(AuthService);
    const done = auth.logout();
    http.expectOne(ApiPaths.logout).flush(null, { status: 204, statusText: 'No Content' });
    await done;
    await render();
    expect(el.querySelector('[data-testid="sign-in-notice"]')?.textContent?.trim()).toBe('You have signed out.');
  });
});
