import { HttpClient } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { AuthService } from '../auth/auth.service';
import { ConnectionService } from '../connection/connection.service';
import { EMMA, problem, settle, testProviders } from '../../testing/test-helpers';
import { ApiError } from './api-error';

describe('apiInterceptor', () => {
  let http: HttpTestingController;
  let client: HttpClient;
  let router: Router;
  let auth: AuthService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    client = TestBed.inject(HttpClient);
    router = TestBed.inject(Router);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => http.verify());

  async function signInAsEmma(): Promise<void> {
    const restore = auth.ensureSession();
    http.expectOne(ApiPaths.me).flush(EMMA);
    await restore;
  }

  it('401 on an API call clears the session and navigates to /sign-in?returnUrl=…', async () => {
    await router.navigateByUrl('/rooms');
    await signInAsEmma();
    const navigate = vi.spyOn(router, 'navigate');

    const call = firstValueFrom(client.get(ApiPaths.rooms));
    http.expectOne(ApiPaths.rooms).flush(problem(401, 'auth.required'), { status: 401, statusText: 'Unauthorized' });

    await expect(call).rejects.toBeInstanceOf(ApiError);
    expect(auth.user()).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/sign-in'], { queryParams: { returnUrl: '/rooms' } });
    expect(auth.consumeNotice()).toBe('session-ended');
  });

  it('401 without a prior session shows no session-ended notice', async () => {
    await router.navigateByUrl('/rooms');
    const call = firstValueFrom(client.get(ApiPaths.rooms));
    http.expectOne(ApiPaths.rooms).flush(problem(401, 'auth.required'), { status: 401, statusText: 'Unauthorized' });
    await expect(call).rejects.toBeInstanceOf(ApiError);
    await settle();
    expect(router.url).toBe('/sign-in?returnUrl=%2Frooms');
    expect(auth.consumeNotice()).toBeNull();
  });

  it('401 on the login call does not redirect', async () => {
    await router.navigateByUrl('/sign-in');
    const navigate = vi.spyOn(router, 'navigate');
    const call = firstValueFrom(client.post(ApiPaths.login, { email: 'a', password: 'b' }));
    http
      .expectOne(ApiPaths.login)
      .flush(problem(401, 'auth.invalid-credentials'), { status: 401, statusText: 'Unauthorized' });
    await expect(call).rejects.toMatchObject({ kind: 'unauthorized', code: 'auth.invalid-credentials' });
    expect(navigate).not.toHaveBeenCalled();
  });

  it('maps ProblemDetails detail to ApiError', async () => {
    const call = firstValueFrom(client.get(ApiPaths.rooms));
    http
      .expectOne(ApiPaths.rooms)
      .flush(problem(409, 'booking.room-conflict', 'Room already booked'), { status: 409, statusText: 'Conflict' });
    await expect(call).rejects.toMatchObject({ kind: 'client', status: 409, detail: 'Room already booked' });
  });

  it('body-less POSTs send {} as application/json (ADR-0007)', () => {
    void firstValueFrom(client.post(ApiPaths.logout, null));
    const req = http.expectOne(ApiPaths.logout);
    expect(req.request.body).toEqual({});
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    req.flush(null, { status: 204, statusText: 'No Content' });
  });

  it.each(['PUT', 'PATCH', 'DELETE'])('body-less %s sends {} as application/json (ADR-0007)', (method) => {
    void firstValueFrom(client.request(method, ApiPaths.rooms));
    const req = http.expectOne(ApiPaths.rooms);
    expect(req.request.method).toBe(method);
    expect(req.request.body).toEqual({});
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    req.flush(null, { status: 204, statusText: 'No Content' });
  });

  it('PUT keeps an existing body and sets application/json', () => {
    void firstValueFrom(client.put(ApiPaths.rooms, { name: 'x' }));
    const req = http.expectOne(ApiPaths.rooms);
    expect(req.request.body).toEqual({ name: 'x' });
    expect(req.request.headers.get('Content-Type')).toBe('application/json');
    req.flush(null, { status: 204, statusText: 'No Content' });
  });

  it('GET is not given a body or JSON content type', () => {
    void firstValueFrom(client.get(ApiPaths.rooms));
    const req = http.expectOne(ApiPaths.rooms);
    expect(req.request.body).toBeNull();
    expect(req.request.headers.has('Content-Type')).toBe(false);
    req.flush([]);
  });

  it('network failure triggers a health ping; ping failure shows the unreachable banner state', async () => {
    const connection = TestBed.inject(ConnectionService);
    const call = firstValueFrom(client.get(ApiPaths.rooms));
    http.expectOne(ApiPaths.rooms).error(new ProgressEvent('error'), { status: 0 });
    await expect(call).rejects.toMatchObject({ kind: 'network' });

    http.expectOne('/health/live').error(new ProgressEvent('error'), { status: 0 });
    await settle();
    expect(connection.state()).toBe('unreachable');

    connection.retryNow();
    http.expectOne('/health/live').flush('Healthy');
    await settle();
    expect(connection.state()).toBe('restored');
  });
});
