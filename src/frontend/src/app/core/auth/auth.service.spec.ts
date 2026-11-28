import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { EMMA, problem, testProviders } from '../../testing/test-helpers';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let auth: AuthService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    auth = TestBed.inject(AuthService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('login success stores the user and sends a JSON POST', async () => {
    const result = auth.login({ email: 'emma@spacepulse.local', password: 'secret' });
    const req = http.expectOne(ApiPaths.login);
    expect(req.request.method).toBe('POST');
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    expect(req.request.body).toEqual({ email: 'emma@spacepulse.local', password: 'secret' });
    req.flush(EMMA);

    await expect(result).resolves.toEqual({ kind: 'success', user: EMMA });
    expect(auth.user()).toEqual(EMMA);
    expect(auth.roleLabel()).toBe('Employee');
  });

  it('login 401 → invalid, no user, no redirect', async () => {
    const result = auth.login({ email: 'emma@spacepulse.local', password: 'wrong' });
    http
      .expectOne(ApiPaths.login)
      .flush(problem(401, 'auth.invalid-credentials', 'Invalid sign-in'), { status: 401, statusText: 'Unauthorized' });

    await expect(result).resolves.toEqual({ kind: 'invalid' });
    expect(auth.user()).toBeNull();
    expect(auth.consumeNotice()).toBeNull();
  });

  it('login 429 → rate-limited with Retry-After seconds', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http.expectOne(ApiPaths.login).flush(problem(429, 'auth.rate-limited'), {
      status: 429,
      statusText: 'Too Many Requests',
      headers: { 'Retry-After': '120' },
    });
    await expect(result).resolves.toEqual({ kind: 'rate-limited', retryAfterSeconds: 120 });
  });

  it('login 429 without Retry-After → retryAfterSeconds null', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http
      .expectOne(ApiPaths.login)
      .flush(problem(429, 'auth.rate-limited'), { status: 429, statusText: 'Too Many Requests' });
    await expect(result).resolves.toEqual({ kind: 'rate-limited', retryAfterSeconds: null });
  });

  it('login 500 → server', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http.expectOne(ApiPaths.login).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    await expect(result).resolves.toEqual({ kind: 'server' });
  });

  it('login 403 request.origin-invalid → server (generic copy), not invalid', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http
      .expectOne(ApiPaths.login)
      .flush(problem(403, 'request.origin-invalid'), { status: 403, statusText: 'Forbidden' });
    await expect(result).resolves.toEqual({ kind: 'server' });
    expect(auth.user()).toBeNull();
  });

  it('login 415 → server (generic copy), not invalid', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http
      .expectOne(ApiPaths.login)
      .flush(problem(415, 'request.unsupported-media-type'), { status: 415, statusText: 'Unsupported Media Type' });
    await expect(result).resolves.toEqual({ kind: 'server' });
  });

  it('login 400 → server (generic copy), not invalid', async () => {
    const result = auth.login({ email: 'a@b.c', password: 'x' });
    http.expectOne(ApiPaths.login).flush(problem(400, 'request.invalid'), { status: 400, statusText: 'Bad Request' });
    await expect(result).resolves.toEqual({ kind: 'server' });
  });

  it('ensureSession calls A3 only once', async () => {
    const first = auth.ensureSession();
    const second = auth.ensureSession();
    http.expectOne(ApiPaths.me).flush(EMMA);
    await expect(first).resolves.toEqual(EMMA);
    await expect(second).resolves.toEqual(EMMA);
    await expect(auth.ensureSession()).resolves.toEqual(EMMA);
    http.expectNone(ApiPaths.me);
  });

  it('logout posts {} and clears state even if the API fails', async () => {
    const restore = auth.ensureSession();
    http.expectOne(ApiPaths.me).flush(EMMA);
    await restore;

    const done = auth.logout();
    const req = http.expectOne(ApiPaths.logout);
    expect(req.request.body).toEqual({});
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    req.flush(null, { status: 500, statusText: 'Error' });
    await done;

    expect(auth.user()).toBeNull();
    expect(auth.consumeNotice()).toBe('signed-out');
  });

  it('safeReturnUrl only allows internal, role-permitted paths', () => {
    expect(auth.safeReturnUrl('/admin/devices', 'FacilityManager')).toBe('/admin/devices');
    expect(auth.safeReturnUrl('/admin/devices', 'Employee')).toBe('/rooms');
    expect(auth.safeReturnUrl('//evil.example', 'Employee')).toBe('/rooms');
    expect(auth.safeReturnUrl('https://evil.example', 'Employee')).toBe('/rooms');
    expect(auth.safeReturnUrl('/sign-in', 'Employee')).toBe('/rooms');
    expect(auth.safeReturnUrl(null, 'Employee')).toBe('/rooms');
  });
});
