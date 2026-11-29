import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, EnvironmentProviders, Provider } from '@angular/core';
import { provideRouter, Routes } from '@angular/router';
import { ApiPaths, EcoTimers, Me, Timers } from '../contracts/rest-spacepulse-api-v1';
import { apiInterceptor } from '../core/http/api.interceptor';
import { DEMO_ECO_TIMERS } from './eco-fixtures';
import { provideFakeHub } from './fake-hub';

@Component({ selector: 'app-dummy', template: '' })
export class DummyPage {}

const DEFAULT_ROUTES: Routes = [{ path: '**', component: DummyPage }];

export const EMMA: Me = { userId: '00000000-0000-0000-0000-000000000001', displayName: 'Emma', role: 'Employee' };
export const FELIX: Me = {
  userId: '00000000-0000-0000-0000-000000000003',
  displayName: 'Felix',
  role: 'FacilityManager',
};

export function testProviders(routes: Routes = DEFAULT_ROUTES): (Provider | EnvironmentProviders)[] {
  return [
    provideRouter(routes),
    provideHttpClient(withInterceptors([apiInterceptor])),
    provideHttpClientTesting(),
    provideFakeHub(),
  ];
}

/** S1 demo-stack timers (rest-api-v1 §2 example). */
export const DEMO_TIMERS: Timers = {
  timeZone: 'Europe/Vienna',
  checkInLeadSeconds: 600,
  gracePeriodSeconds: 60,
  staleThresholdSeconds: 30,
  overrides: ['gracePeriodSeconds'],
};

/** Answers every pending S1 request (TimersService caches the first success) and every pending E2 request. */
export function flushTimers(
  http: HttpTestingController,
  timers: Timers = DEMO_TIMERS,
  ecoTimers: EcoTimers = DEMO_ECO_TIMERS,
): void {
  http
    .match(ApiPaths.settingsTimers)
    .filter((req) => !req.cancelled)
    .forEach((req) => req.flush(timers));
  http
    .match(ApiPaths.settingsEcoTimers)
    .filter((req) => !req.cancelled)
    .forEach((req) => req.flush(ecoTimers));
}

/** Flushes microtasks (promise chains inside services/guards). */
export async function settle(times = 5): Promise<void> {
  for (let i = 0; i < times; i++) await Promise.resolve();
}

export function problem(status: number, code: string, detail?: string): Record<string, unknown> {
  return { type: `https://spacepulse.local/problems/${code}`, title: code, status, code, detail };
}

export function ignoreHealthPings(http: HttpTestingController): void {
  http.match('/health/live').forEach((req) => req.flush('Healthy'));
}

/**
 * Flushes the single live request for `url`. Requests cancelled by `forkJoin` when a sibling failed stay in
 * the controller's list, so `expectOne` would see them too.
 */
export function flushLive(http: HttpTestingController, url: string, body: unknown): void {
  const live = http.match(url).filter((req) => !req.cancelled);
  if (live.length !== 1) throw new Error(`Expected one live request for ${url}, found ${live.length}`);
  live[0].flush(body as object);
}
