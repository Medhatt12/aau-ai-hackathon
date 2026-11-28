import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, Device, Room } from '../../contracts/rest-spacepulse-api-v1';
import { SimulationIndicator } from '../../core/simulation/simulation-indicator';
import { ignoreHealthPings, testProviders } from '../../testing/test-helpers';
import { DevicesPage } from './devices-page';

const ROOMS: Room[] = [
  { roomId: 'orion', name: 'Orion', capacity: 6, equipment: ['display'] },
  { roomId: 'vega', name: 'Vega', capacity: 4, equipment: [] },
];

describe('DevicesPage', () => {
  let fixture: ComponentFixture<DevicesPage>;
  let http: HttpTestingController;
  let el: HTMLElement;

  beforeEach(() => {
    vi.useFakeTimers({ now: new Date(2026, 10, 27, 14, 2, 0) });
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    fixture?.destroy();
    vi.useRealTimers();
  });

  function devices(now: Date): Device[] {
    return [
      {
        deviceId: 'sim-vega-01',
        roomId: 'vega',
        evidenceClass: 'SIMULATED',
        connection: 'Online',
        lastSeenUtc: new Date(now.getTime() - 7_000).toISOString(),
      },
      {
        deviceId: 'sim-orion-01',
        roomId: 'orion',
        evidenceClass: 'SIMULATED',
        connection: 'Offline',
        lastSeenUtc: new Date(now.getTime() - 120_000).toISOString(),
      },
      // Contract violation on purpose: missing evidence must never be upgraded to HW-*
      { deviceId: 'x-unknown', roomId: '', connection: 'Unknown' } as unknown as Device,
    ];
  }

  function rowsText(): string[][] {
    return Array.from(el.querySelectorAll('[data-testid="device-row"]')).map((tr) =>
      Array.from(tr.querySelectorAll('td')).map((td) => (td.textContent ?? '').replace(/\s+/g, ' ').trim()),
    );
  }

  async function start(): Promise<void> {
    fixture = TestBed.createComponent(DevicesPage);
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    http.expectOne(ApiPaths.rooms).flush(ROOMS);
    http.expectOne(ApiPaths.devices).flush(devices(new Date()));
    fixture.detectChanges();
  }

  it('renders evidence badge text, connection status text, sorted Offline → Unknown → Online', async () => {
    await start();

    expect(el.querySelector('caption')?.textContent?.trim()).toBe('Devices (3)');
    expect(el.querySelector('[data-testid="devices-summary"]')?.textContent?.trim()).toBe(
      '3 devices · 1 online · 1 offline · 1 unknown',
    );
    expect(rowsText()).toEqual([
      ['sim-orion-01', 'Orion', 'SIMULATED', 'Offline', '2 min ago'],
      ['x-unknown', 'Not assigned', 'Source unknown', 'Unknown', 'Never'],
      ['sim-vega-01', 'Vega', 'SIMULATED', 'Online', '5 s ago'],
    ]);
    expect(el.querySelector('[data-testid="evidence-legend"]')?.textContent).toContain(
      'SIMULATED — produced by the SpacePulse device simulator.',
    );
    expect(TestBed.inject(SimulationIndicator).active()).toBe(true);
  });

  it('treats data older than 30 s as Unknown with "No data since hh:mm"', async () => {
    await start();
    expect(rowsText().map((r) => r[3])).toContain('Online');

    // Every following refresh fails (backend gone).
    for (let i = 0; i < 4; i++) {
      await vi.advanceTimersByTimeAsync(10_000);
      http.match(ApiPaths.devices).forEach((req) => req.flush(null, { status: 503, statusText: 'Unavailable' }));
      ignoreHealthPings(http);
    }
    fixture.detectChanges();

    const connections = rowsText().map((r) => r[3]);
    expect(connections.every((c) => c.startsWith('Unknown'))).toBe(true);
    expect(connections[0]).toContain('No data since 14:02');
    expect(el.textContent).not.toContain('Online');
    expect(el.querySelector('[data-testid="page-alert"]')?.textContent).toContain("Devices couldn't be loaded.");
    expect(el.querySelector('[data-testid="devices-summary"]')?.textContent?.trim()).toBe(
      '3 devices · 0 online · 0 offline · 3 unknown',
    );
  });

  it('403 from D1 renders Not permitted', async () => {
    fixture = TestBed.createComponent(DevicesPage);
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    http.expectOne(ApiPaths.rooms).flush(ROOMS);
    http.expectOne(ApiPaths.devices).flush({ code: 'auth.forbidden' }, { status: 403, statusText: 'Forbidden' });
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="not-permitted"]')).not.toBeNull();
    expect(el.querySelector('table')).toBeNull();
  });
});
