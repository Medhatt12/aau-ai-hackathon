import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, EMPTY, exhaustMap, forkJoin, interval, map, merge, Observable, of, Subject, timer } from 'rxjs';
import { Device } from '../../contracts/rest-spacepulse-api-v1';
import { PageHeading } from '../../core/a11y/page-heading';
import { ApiError, asApiError } from '../../core/http/api-error';
import { SimulationIndicator } from '../../core/simulation/simulation-indicator';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { formatClock, formatLastSeen } from '../../shared/time/format';
import { ConnectionStatus } from '../../shared/ui/connection-status';
import { EvidenceBadge } from '../../shared/ui/evidence-badge';
import { PageAlert } from '../../shared/ui/page-alert';
import { NotPermitted } from '../errors/error-pages';
import { SKELETON_DELAY_MS } from '../rooms/rooms-page';
import {
  applyOrder,
  compareRows,
  DeviceRow,
  isStale,
  POLL_INTERVAL_MS,
  roomNameMap,
  summarize,
  summaryText,
  TICK_MS,
  toRows,
} from './device-view';

type FetchResult =
  | { readonly ok: true; readonly devices: Device[]; readonly roomNames: ReadonlyMap<string, string> | null }
  | { readonly ok: false; readonly error: ApiError };

/** FacilityManager devices page (ITER-00 subset of admin-device-health-and-simulation.md). */
@Component({
  selector: 'app-devices-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, EvidenceBadge, ConnectionStatus, NotPermitted],
  host: { class: 'block sp-route-fade' },
  template: `
    @if (forbidden()) {
      <app-not-permitted />
    } @else {
      <h1 #heading appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Devices</h1>
      @if (rows(); as list) {
        <p class="mt-1 text-text-muted tabular-nums" data-testid="devices-summary">{{ summaryLine() }}</p>
      }

      <div class="mt-6" [attr.aria-busy]="(loading() && !rows()) || null">
        @if (error(); as message) {
          <app-page-alert
            class="mb-4 block"
            [message]="message"
            [actionLabel]="retryable() ? 'Try again' : null"
            [announceSeq]="errorAnnounceSeq()"
            [busy]="loading()"
            (action)="retry()"
          />
        }

        @if (loading() && !rows()) {
          <span class="sr-only">Loading devices…</span>
          @if (showSkeleton()) {
            <div aria-hidden="true" class="space-y-2">
              @for (i of skeletonRows; track i) {
                <div class="sp-skeleton h-10 w-full"></div>
              }
            </div>
          }
        }

        @if (rows(); as list) {
          @if (list.length === 0) {
            <p class="rounded-lg bg-surface p-6 text-text-muted shadow-sm">No devices registered yet.</p>
          } @else {
            <div (focusin)="focusInside.set(true)" (focusout)="focusInside.set(false)">
              <!-- md and up: real table -->
              <div class="hidden overflow-x-auto rounded-lg bg-surface shadow-sm md:block">
                <table class="w-full text-left text-sm" data-testid="devices-table">
                  <caption class="caption-top px-4 py-2 text-left text-sm font-medium text-text-muted">
                    Devices ({{ list.length }})
                  </caption>
                  <thead class="bg-surface-muted">
                    <tr>
                      <th scope="col" class="px-4 py-3 font-semibold">Device</th>
                      <th scope="col" class="px-4 py-3 font-semibold">Room</th>
                      <th scope="col" class="px-4 py-3 font-semibold">Evidence</th>
                      <th scope="col" class="px-4 py-3 font-semibold">Connection</th>
                      <th scope="col" class="px-4 py-3 font-semibold">Last seen</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (row of list; track row.deviceId) {
                      <tr class="border-t border-border" data-testid="device-row">
                        <td class="px-4 py-3 font-mono">{{ row.deviceId }}</td>
                        <td class="px-4 py-3">{{ row.roomName }}</td>
                        <td class="px-4 py-3"><app-evidence-badge [evidence]="row.evidenceClass" /></td>
                        <td class="px-4 py-3">
                          <app-connection-status [connection]="row.connection" [secondary]="staleText()" />
                        </td>
                        <td class="px-4 py-3 text-text-muted tabular-nums">
                          @if (row.lastSeenUtc; as iso) {
                            <time [attr.datetime]="iso">{{ lastSeen(iso) }}</time>
                          } @else {
                            Never
                          }
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>

              <!-- below md: cards with the same five fields as labelled text -->
              <ul class="space-y-3 md:hidden" data-testid="devices-cards">
                @for (row of list; track row.deviceId) {
                  <li class="rounded-lg bg-surface p-4 text-sm shadow-sm">
                    <p class="font-mono text-base break-all">{{ row.deviceId }}</p>
                    <dl class="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-2">
                      <dt class="text-text-muted">Room:</dt>
                      <dd>{{ row.roomName }}</dd>
                      <dt class="text-text-muted">Evidence:</dt>
                      <dd><app-evidence-badge [evidence]="row.evidenceClass" /></dd>
                      <dt class="text-text-muted">Connection:</dt>
                      <dd><app-connection-status [connection]="row.connection" [secondary]="staleText()" /></dd>
                      <dt class="text-text-muted">Last seen:</dt>
                      <dd class="text-text-muted tabular-nums">
                        @if (row.lastSeenUtc; as iso) {
                          <time [attr.datetime]="iso">{{ lastSeen(iso) }}</time>
                        } @else {
                          Never
                        }
                      </dd>
                    </dl>
                  </li>
                }
              </ul>
            </div>

            <p class="mt-4 text-sm text-text-muted" data-testid="evidence-legend">
              Evidence: SIMULATED — produced by the SpacePulse device simulator. HW-REMOTE — real hardware operated
              remotely (Infineon Live Lab). HW-PHYSICAL — real hardware on site.
            </p>
          }
        }
      </div>
    }
  `,
})
export class DevicesPage {
  private readonly api = inject(SpacePulseApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  private readonly devices = signal<readonly Device[] | null>(null);
  private readonly roomNames = signal<ReadonlyMap<string, string> | null>(null);
  private readonly lastSuccessAt = signal<Date | null>(null);
  private readonly order = signal<readonly string[]>([]);
  private readonly now = signal(new Date());
  private readonly retry$ = new Subject<void>();
  private focusHeadingOnSuccess = false;
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;

  protected readonly loading = signal(true);
  protected readonly showSkeleton = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly retryable = signal(true);
  /** Non-null only when the current error came from a user "Try again" (UX-04). */
  protected readonly errorAnnounceSeq = signal<number | null>(null);
  private announceCounter = 0;
  protected readonly forbidden = signal(false);
  protected readonly focusInside = signal(false);
  protected readonly skeletonRows = [1, 2, 3, 4];

  protected readonly stale = computed(() => isStale(this.lastSuccessAt(), this.now()));

  protected readonly rows = computed<readonly DeviceRow[] | null>(() => {
    const devices = this.devices();
    if (devices === null) return null;
    return applyOrder(toRows(devices, this.roomNames(), this.stale()), this.order());
  });

  protected readonly summaryLine = computed(() => summaryText(summarize(this.rows() ?? [])));

  /** "No data since 14:02" while the stale rule applies. */
  protected readonly staleText = computed(() => {
    const since = this.lastSuccessAt();
    return this.stale() && since ? `No data since ${formatClock(since)}` : null;
  });

  constructor() {
    const simulation = inject(SimulationIndicator);
    const unregister = simulation.register(
      computed(() => (this.devices() ?? []).some((d) => d.evidenceClass === 'SIMULATED')),
    );
    this.destroyRef.onDestroy(() => {
      unregister();
      clearTimeout(this.skeletonTimer);
    });

    this.skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);

    interval(TICK_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.now.set(new Date()));

    merge(timer(0, POLL_INTERVAL_MS), this.retry$)
      .pipe(
        exhaustMap(() => (this.forbidden() ? EMPTY : this.fetch())),
        takeUntilDestroyed(),
      )
      .subscribe((result) => this.apply(result));
  }

  protected lastSeen(iso: string): string {
    return formatLastSeen(iso, this.now());
  }

  protected retry(): void {
    this.focusHeadingOnSuccess = true;
    this.loading.set(true);
    this.retry$.next();
  }

  private fetch(): Observable<FetchResult> {
    const rooms$ = this.roomNames()
      ? of(this.roomNames())
      : this.api.getRooms().pipe(
          map((rooms) => roomNameMap(rooms)),
          catchError(() => of(null)),
        );
    return forkJoin({ devices: this.api.getDevices(), roomNames: rooms$ }).pipe(
      map(({ devices, roomNames }): FetchResult => ({ ok: true, devices, roomNames })),
      catchError((err: unknown) => of<FetchResult>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(result: FetchResult): void {
    clearTimeout(this.skeletonTimer);
    this.loading.set(false);
    const now = new Date();
    this.now.set(now);

    if (result.ok) {
      this.devices.set(result.devices);
      if (result.roomNames) this.roomNames.set(result.roomNames);
      this.lastSuccessAt.set(now);
      this.error.set(null);
      this.errorAnnounceSeq.set(null);
      if (!this.focusInside()) {
        // Re-sort only when focus is not inside the list (rows never jump under the user).
        const sorted = toRows(result.devices, this.roomNames(), false).sort(compareRows);
        this.order.set(sorted.map((r) => r.deviceId));
      }
      if (this.focusHeadingOnSuccess) {
        this.focusHeadingOnSuccess = false;
        this.heading()?.nativeElement.focus();
      }
      return;
    }

    const userInitiated = this.focusHeadingOnSuccess;
    this.focusHeadingOnSuccess = false;
    switch (result.error.kind) {
      case 'unauthorized':
        return; // interceptor navigates to sign-in
      case 'forbidden':
        this.forbidden.set(true);
        return;
      case 'rate-limited':
        this.error.set('Too many requests. Try again in a moment.');
        this.retryable.set(false);
        break;
      default:
        this.error.set("Devices couldn't be loaded.");
        this.retryable.set(true);
    }
    // Background poll / initial load errors are static text; only "Try again" failures are alerts.
    this.errorAnnounceSeq.set(userInitiated ? ++this.announceCounter : null);
  }
}
