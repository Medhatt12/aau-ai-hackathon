import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from '../../app.routes';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { EMMA, FELIX, testProviders } from '../../testing/test-helpers';

describe('route guards', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders(routes) });
    http = TestBed.inject(HttpTestingController);
  });

  async function navigateWithSession(
    url: string,
    respondToMe: (request: TestRequest) => void,
  ): Promise<RouterTestingHarness> {
    const harness = await RouterTestingHarness.create();
    const navigation = harness.navigateByUrl(url);
    // Wait (macrotask-wise) until the guard has issued A3. `match()` removes matched requests
    // from the open list, so the captured request is handed to the caller.
    let pending: TestRequest[] = [];
    for (let i = 0; i < 50 && pending.length === 0; i++) {
      await new Promise((resolve) => setTimeout(resolve, 0));
      pending = http.match(ApiPaths.me);
    }
    expect(pending.length).toBe(1);
    respondToMe(pending[0]);
    await navigation;
    harness.detectChanges();
    return harness;
  }

  it('no session → /sign-in?returnUrl=<path>', async () => {
    await navigateWithSession('/admin/devices', (me) =>
      me.flush(null, { status: 401, statusText: 'Unauthorized' }),
    );
    expect(TestBed.inject(Router).url).toBe('/sign-in?returnUrl=%2Fadmin%2Fdevices');
  });

  it('Employee on /admin/devices → Not permitted in place (no redirect, no D1 call)', async () => {
    const harness = await navigateWithSession('/admin/devices', (me) => me.flush(EMMA));
    await harness.fixture.whenStable();

    expect(TestBed.inject(Router).url).toBe('/admin/devices');
    const root = harness.routeNativeElement as HTMLElement;
    expect(root.querySelector('[data-testid="not-permitted"]')).not.toBeNull();
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('Not permitted');
    expect(root.textContent).toContain("Facility manager access needed. You're signed in as Emma (Employee).");
    http.expectNone(ApiPaths.devices);
  });

  it('FacilityManager on /admin/devices → Devices page', async () => {
    const harness = await navigateWithSession('/admin/devices', (me) => me.flush(FELIX));
    const root = harness.routeNativeElement as HTMLElement;
    expect(root.querySelector('h1')?.textContent?.trim()).toBe('Devices');
    expect(root.querySelector('[data-testid="not-permitted"]')).toBeNull();
  });

  it('signed-in user visiting /sign-in is redirected to /rooms', async () => {
    await navigateWithSession('/sign-in', (me) => me.flush(EMMA));
    expect(TestBed.inject(Router).url).toBe('/rooms');
  });

  it('/ without a session → /sign-in without returnUrl', async () => {
    await navigateWithSession('/', (me) =>
      me.flush(null, { status: 401, statusText: 'Unauthorized' }),
    );
    expect(TestBed.inject(Router).url).toBe('/sign-in');
  });
});
