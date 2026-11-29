import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ac3Sustainability, DEMO_ECO_TIMERS } from '../testing/eco-fixtures';
import { testProviders } from '../testing/test-helpers';
import { SpacePulseApi } from './spacepulse-api';

describe('SpacePulseApi — v1.2 E1/E2', () => {
  let http: HttpTestingController;
  let api: SpacePulseApi;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    api = TestBed.inject(SpacePulseApi);
  });

  afterEach(() => http.verify());

  it('E1 GET /api/v1/sustainability/today passes the unrounded payload through', () => {
    let result: unknown;
    api.getSustainabilityToday().subscribe((data) => (result = data));
    const req = http.expectOne('/api/v1/sustainability/today');
    expect(req.request.method).toBe('GET');
    req.flush(ac3Sustainability());
    expect(result).toEqual(ac3Sustainability());
  });

  it('E2 GET /api/v1/settings/eco-timers', () => {
    let result: unknown;
    api.getEcoTimers().subscribe((data) => (result = data));
    const req = http.expectOne('/api/v1/settings/eco-timers');
    expect(req.request.method).toBe('GET');
    req.flush(DEMO_ECO_TIMERS);
    expect(result).toEqual(DEMO_ECO_TIMERS);
  });
});
