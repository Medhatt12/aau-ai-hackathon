import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ApiPaths, Room } from '../../contracts/rest-spacepulse-api-v1';
import { ignoreHealthPings, problem, settle, testProviders } from '../../testing/test-helpers';
import { RoomsPage } from './rooms-page';

/** Seed rooms — docs/architecture/seed-data.md §2. */
const SEED_ROOMS: Room[] = [
  { roomId: 'orion', name: 'Orion', capacity: 6, equipment: ['display'] },
  { roomId: 'vega', name: 'Vega', capacity: 4, equipment: [] },
  { roomId: 'lyra', name: 'Lyra', capacity: 12, equipment: ['display', 'video-conference'] },
  { roomId: 'nova', name: 'Nova', capacity: 2, equipment: [] },
  { roomId: 'polaris', name: 'Polaris', capacity: 8, equipment: ['display', 'whiteboard'] },
  { roomId: 'cygnus', name: 'Cygnus', capacity: 10, equipment: ['display', 'video-conference', 'whiteboard'] },
  { roomId: 'atlas', name: 'Atlas', capacity: 4, equipment: ['whiteboard'] },
];

describe('RoomsPage', () => {
  let fixture: ComponentFixture<RoomsPage>;
  let http: HttpTestingController;
  let el: HTMLElement;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: testProviders() });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(RoomsPage);
    el = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
  });

  afterEach(() => {
    fixture.destroy();
    http.verify();
  });

  function cards(): string[][] {
    return Array.from(el.querySelectorAll('[data-testid="room-list"] article')).map((article) =>
      Array.from(article.querySelectorAll('h2, p')).map((n) => (n.textContent ?? '').replace(/\s+/g, ' ').trim()),
    );
  }

  it('renders the 7 seeded rooms with name, capacity and equipment', () => {
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    fixture.detectChanges();

    expect(el.querySelector('h1')?.textContent?.trim()).toBe('Rooms');
    expect(el.querySelector('[data-testid="rooms-count"]')?.textContent?.trim()).toBe('7 rooms');
    expect(cards()).toEqual([
      ['Orion', 'Capacity 6', 'Display'],
      ['Vega', 'Capacity 4', 'No equipment listed'],
      ['Lyra', 'Capacity 12', 'Display · Video conference'],
      ['Nova', 'Capacity 2', 'No equipment listed'],
      ['Polaris', 'Capacity 8', 'Display · Whiteboard'],
      ['Cygnus', 'Capacity 10', 'Display · Video conference · Whiteboard'],
      ['Atlas', 'Capacity 4', 'Whiteboard'],
    ]);
  });

  it('shows no availability/status text (read-only overview, ITER-00)', () => {
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    fixture.detectChanges();

    const text = el.textContent ?? '';
    for (const word of ['Free', 'Occupied', 'Busy', 'Available', 'Unknown', 'No sensor']) {
      expect(text).not.toContain(word);
    }
  });

  it('initial-load error renders static text (no role="alert") with "Try again" that reloads the list', async () => {
    http.expectOne(ApiPaths.rooms).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    fixture.detectChanges();

    const alert = el.querySelector('[data-testid="page-alert"]');
    expect(alert?.textContent).toContain("Rooms couldn't be loaded.");
    expect(el.querySelector('[role="alert"]')).toBeNull();
    const retry = alert?.querySelector('button');
    expect(retry?.textContent?.trim()).toBe('Try again');
    expect(el.querySelector('[data-testid="room-list"]')).toBeNull();

    retry?.click();
    fixture.detectChanges();
    http.expectOne(ApiPaths.rooms).flush(SEED_ROOMS);
    fixture.detectChanges();
    await settle();

    expect(el.querySelector('[data-testid="page-alert"]')).toBeNull();
    expect(cards().length).toBe(7);
    expect(document.activeElement).toBe(el.querySelector('h1'));
    ignoreHealthPings(http);
  });

  it('"Try again" failure renders the message with role="alert" and keeps focus on the button', () => {
    http.expectOne(ApiPaths.rooms).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    fixture.detectChanges();
    const retry = el.querySelector<HTMLButtonElement>('[data-testid="page-alert"] button');
    retry?.focus();
    retry?.click();
    fixture.detectChanges();

    http.expectOne(ApiPaths.rooms).flush(problem(500, 'server.error'), { status: 500, statusText: 'Error' });
    fixture.detectChanges();

    const live = el.querySelectorAll('[role="alert"]');
    expect(live.length).toBe(1);
    expect(live[0].textContent?.trim()).toBe("Rooms couldn't be loaded.");
    expect(document.activeElement).toBe(retry);
    ignoreHealthPings(http);
  });
});
