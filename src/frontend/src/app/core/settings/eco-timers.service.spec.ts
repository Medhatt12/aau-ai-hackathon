import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { DEFAULT_ECO_TIMERS, DEMO_ECO_TIMERS } from '../../testing/eco-fixtures';
import { problem, testProviders } from '../../testing/test-helpers';
import { ecoDemoFooter, ecoTimersAssumption, EcoTimersService } from './eco-timers.service';

describe('EcoTimersService (E2, US-020-AC9)', () => {
  let http: HttpTestingController;
  let service: EcoTimersService;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    service = TestBed.inject(EcoTimersService);
  });

  afterEach(() => http.verify());

  it('fetches once per session and caches', () => {
    service.ensureLoaded();
    service.ensureLoaded(); // in flight → no second request
    http.expectOne(ApiPaths.settingsEcoTimers).flush(DEMO_ECO_TIMERS);
    expect(service.timers()?.ecoVacantDelaySeconds).toBe(60);
    service.ensureLoaded();
    http.expectNone(ApiPaths.settingsEcoTimers);
  });

  it('failure is silent and retried on the next call; malformed payloads ignored', () => {
    service.ensureLoaded();
    http.expectOne(ApiPaths.settingsEcoTimers).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    expect(service.timers()).toBeNull();
    service.ensureLoaded();
    http.expectOne(ApiPaths.settingsEcoTimers).flush({ ecoVacantDelaySeconds: 'x' });
    expect(service.timers()).toBeNull();
  });

  it('footer only with demo overrides of D or M; assumption text with / without "(demo setting)"', () => {
    expect(ecoDemoFooter(DEMO_ECO_TIMERS)).toBe('Eco after 1 min vacant · Eco re-switch ≥ 1 min (demo setting)');
    expect(ecoDemoFooter(DEFAULT_ECO_TIMERS)).toBeNull();
    expect(ecoDemoFooter({ ...DEFAULT_ECO_TIMERS, ecoLookaheadSeconds: 60, overrides: ['ecoLookaheadSeconds'] })).toBeNull();
    expect(ecoDemoFooter(null)).toBeNull();
    expect(ecoTimersAssumption(DEMO_ECO_TIMERS)).toBe(
      'Eco timers: Eco after 1 min vacant · Eco re-switch ≥ 1 min (demo setting)',
    );
    expect(ecoTimersAssumption(DEFAULT_ECO_TIMERS)).toBe('Eco timers: Eco after 10 min vacant · Eco re-switch ≥ 5 min');
  });
});
