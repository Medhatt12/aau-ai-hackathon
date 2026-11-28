import { HttpTestingController } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HealthPaths } from '../contracts/rest-spacepulse-api-v1';
import { ConnectionService } from '../core/connection/connection.service';
import { settle, testProviders } from '../testing/test-helpers';
import { ConnectionBanner } from './connection-banner';

@Component({
  imports: [ConnectionBanner],
  template: `
    <app-connection-banner />
    <button type="button" data-testid="outside">Elsewhere</button>
    <main id="main" tabindex="-1"><h1 tabindex="-1">Rooms</h1></main>
  `,
})
class Host {}

describe('ConnectionBanner', () => {
  let fixture: ComponentFixture<Host>;
  let http: HttpTestingController;
  let connection: ConnectionService;
  let el: HTMLElement;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    connection = TestBed.inject(ConnectionService);
    fixture = TestBed.createComponent(Host);
    el = fixture.nativeElement as HTMLElement;
    await fixture.whenStable();

    // Lose the connection: failure report → health ping fails → "unreachable" banner.
    connection.reportFailure();
    http.expectOne(HealthPaths.live).error(new ProgressEvent('error'));
    await settle();
    await fixture.whenStable();
  });

  afterEach(() => {
    fixture.destroy();
    http.verify();
  });

  function retryButton(): HTMLButtonElement {
    const button = el.querySelector<HTMLButtonElement>('[data-testid="connection-banner"] button');
    if (!button) throw new Error('Retry now missing');
    return button;
  }

  async function retrySucceeds(): Promise<void> {
    retryButton().click();
    http.expectOne(HealthPaths.live).flush('Healthy');
    await settle();
    await fixture.whenStable();
  }

  it('moves focus to the page h1 (never body) when "Retry now" succeeds and the button is removed (UX-03)', async () => {
    expect(connection.state()).toBe('unreachable');
    retryButton().focus();
    expect(document.activeElement).toBe(retryButton());

    await retrySucceeds();

    expect(connection.state()).toBe('restored');
    expect(el.querySelector('[data-testid="connection-banner"] button')).toBeNull();
    expect(document.activeElement).not.toBe(document.body);
    expect(document.activeElement).toBe(el.querySelector('main h1'));
  });

  it('does not move focus when focus was outside the banner', async () => {
    const outside = el.querySelector<HTMLButtonElement>('[data-testid="outside"]');
    outside?.focus();

    await retrySucceeds();

    expect(connection.state()).toBe('restored');
    expect(document.activeElement).toBe(outside);
  });
});
