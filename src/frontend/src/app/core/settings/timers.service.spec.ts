import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { ORG_TIME_ZONE, orgTimeZone, setOrgTimeZone } from '../../shared/time/org-time';
import { DEMO_TIMERS, problem, testProviders } from '../../testing/test-helpers';
import { TimersService } from './timers.service';

describe('TimersService (S1, design §4.7)', () => {
  let http: HttpTestingController;
  let timers: TimersService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    timers = TestBed.inject(TimersService);
  });

  afterEach(() => {
    http.verify();
    setOrgTimeZone(ORG_TIME_ZONE);
  });

  it('fetches once per session, caches, and applies the org time zone', () => {
    timers.ensureLoaded();
    timers.ensureLoaded(); // in flight → no second request
    http.expectOne(ApiPaths.settingsTimers).flush({ ...DEMO_TIMERS, timeZone: 'Europe/Berlin', staleThresholdSeconds: 45 });
    expect(timers.timers()?.gracePeriodSeconds).toBe(60);
    expect(timers.staleThresholdSeconds()).toBe(45);
    expect(orgTimeZone()).toBe('Europe/Berlin');
    timers.ensureLoaded();
    http.expectNone(ApiPaths.settingsTimers);
  });

  it('failure is silent: default stale threshold 30 s, retried on the next call; malformed payloads ignored', () => {
    timers.ensureLoaded();
    http.expectOne(ApiPaths.settingsTimers).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    expect(timers.timers()).toBeNull();
    expect(timers.staleThresholdSeconds()).toBe(30);
    timers.ensureLoaded();
    http.expectOne(ApiPaths.settingsTimers).flush({ timeZone: 'Europe/Vienna' });
    expect(timers.timers()).toBeNull();
  });
});
