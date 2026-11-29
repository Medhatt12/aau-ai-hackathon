import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, EMPTY, exhaustMap, interval, map, Observable, of, Subject } from 'rxjs';
import { Room, SustainabilityToday } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { ApiError, asApiError } from '../../core/http/api-error';
import { EcoTimersService } from '../../core/settings/eco-timers.service';
import { SimulationIndicator } from '../../core/simulation/simulation-indicator';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { BTN_SECONDARY } from '../../shared/ui/button-classes';
import { EvidenceBadge } from '../../shared/ui/evidence-badge';
import { Icon } from '../../shared/ui/icon';
import { PageAlert } from '../../shared/ui/page-alert';
import { NotPermitted } from '../errors/error-pages';
import { EcoIcon } from '../live/eco-icon';
import { ModeValue } from '../live/mode-value';
import {
  deriveSustainability,
  FIGURE_NOT_AVAILABLE,
  isSustainabilityToday,
  NO_EMISSION_FACTOR,
  noIndicatorNotes,
  REFRESH_INTERVAL_MS,
  SustainabilityView,
} from './sustainability-view';

const SKELETON_DELAY_MS = 300;

/**
 * `initial` first load · `retry` "Try again" of the load-error alert · `auto` 30 s poll / tab visible again ·
 * `manual` Refresh button · `refresh-retry` "Try again" of the refresh-error notice.
 */
type LoadMode = 'initial' | 'retry' | 'auto' | 'manual' | 'refresh-retry';
type Outcome =
  | { readonly ok: true; readonly data: SustainabilityToday }
  | { readonly ok: false; readonly error: ApiError | null };

const KPI_TILE = 'relative rounded-lg bg-surface p-4 shadow-sm lg:p-6';
const KPI_LABEL = 'text-sm font-medium text-text-muted';
const KPI_SECONDARY = 'mt-1 text-sm text-text-muted';
const KPI_NOT_AVAILABLE = 'mt-2 text-base text-text-muted';

/**
 * Sustainability dashboard (`/sustainability`, FacilityManager) — eco-mode-and-sustainability-dashboard.md Part B,
 * US-023 AC1–AC9. Figures from E1 only (no client-side calculation besides display rounding); every kWh / CO2e
 * figure says "Estimate"; SIMULATED notice + badges; auto-refresh every 30 s while the tab is visible (silent),
 * manual Refresh announced. API 403 ⇒ Not permitted view in place.
 */
@Component({
  selector: 'app-sustainability-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, EcoIcon, EvidenceBadge, ModeValue, NotPermitted],
  host: { class: 'block sp-route-fade' },
  template: `
    @if (forbidden()) {
      <app-not-permitted />
    } @else {
      <div class="flex flex-col gap-3 md:flex-row md:items-start md:justify-between">
        <div>
          <h1 #heading appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Sustainability</h1>
          @if (view(); as v) {
            <p class="mt-1 text-sm text-text-muted tabular-nums" data-testid="sus-header-line">
              Today since {{ v.periodStartText }} · As of
              <time class="whitespace-nowrap" [attr.datetime]="v.asOfIso">{{ v.asOfText }}</time> · updates every 30 s
            </p>
          } @else if (loadState() === 'loading' && showSkeleton()) {
            <div aria-hidden="true" class="sp-skeleton mt-2 h-4 w-72 max-w-full"></div>
          }
        </div>
        @if (view()) {
          <button
            type="button"
            [class]="refreshClasses"
            [attr.aria-busy]="refreshing() || null"
            data-testid="sus-refresh"
            (click)="refresh()"
          >
            <app-eco-icon name="refresh-cw" />{{ refreshing() ? 'Refreshing…' : 'Refresh' }}
          </button>
        }
      </div>

      @if (refreshFailed() && view(); as v) {
        <div
          #refreshNotice
          class="mt-3 flex flex-wrap items-center gap-3 rounded-md border-l-4 border-warning bg-surface p-3 shadow-sm"
          data-testid="sus-refresh-error"
        >
          <app-icon name="circle-alert" [size]="20" class="text-warning" />
          <p class="text-text">Couldn't refresh the figures. Showing figures as of {{ v.asOfText }}.</p>
          <button
            type="button"
            [class]="tryAgainClasses"
            [attr.aria-busy]="refreshing() || null"
            (click)="load('refresh-retry')"
          >
            Try again
          </button>
        </div>
      }

      <p
        class="mt-4 flex items-start gap-2 rounded-md border-l-4 border-sim bg-surface p-3 text-text"
        data-testid="sus-simulated-notice"
      >
        <app-icon name="flask-conical" class="mt-1" /><span
          ><span class="font-semibold">SIMULATED</span> data — rooms and indicators are simulated; figures are
          estimates, not measurements.</span
        >
      </p>

      @if (loadState() === 'error') {
        <app-page-alert
          class="mt-4 block"
          message="Sustainability figures couldn't be loaded."
          actionLabel="Try again"
          [announceSeq]="errorAnnounceSeq()"
          [busy]="loading()"
          (action)="load('retry')"
        />
      } @else if (view(); as v) {
        <section class="mt-6" aria-labelledby="sus-figures-heading">
          <h2 id="sus-figures-heading" class="sr-only">Today's figures</h2>
          <ul class="grid gap-4 md:grid-cols-2 xl:grid-cols-4" data-testid="sus-kpis">
            <li [class]="kpiTile" data-testid="kpi-energy">
              <p [class]="kpiLabel">
                <span data-testid="kpi-label">Energy saved by Eco mode</span><span class="sr-only">: </span>
              </p>
              @if (v.kwh; as kwh) {
                <p class="mt-2 text-text" data-testid="kpi-value">
                  <span class="text-base font-medium">Estimate: </span
                  ><span class="text-2xl font-bold whitespace-nowrap tabular-nums md:text-3xl">{{ kwh }} kWh</span>
                </p>
                <p [class]="kpiSecondary">From confirmed Eco time in {{ v.roomsLabel }}</p>
              } @else {
                <p [class]="kpiNotAvailable" data-testid="kpi-value">Not available</p>
                <p [class]="kpiSecondary">{{ figureNotAvailable }}</p>
              }
            </li>
            <li [class]="kpiTile" data-testid="kpi-co2e">
              <p [class]="kpiLabel">
                <span data-testid="kpi-label">CO2e avoided</span><span class="sr-only">: </span>
              </p>
              @if (v.co2e; as co2e) {
                <p class="mt-2 text-text" data-testid="kpi-value">
                  <span class="text-2xl font-bold whitespace-nowrap tabular-nums md:text-3xl">≈ {{ co2e }} kg CO2e</span
                  ><span class="text-base font-medium"> (Estimate)</span>
                </p>
                <p [class]="kpiSecondary">Emission factor: {{ v.emissionFactor }} kg CO2e/kWh (configured assumption)</p>
              } @else {
                <p [class]="kpiNotAvailable" data-testid="kpi-value">Not available</p>
                <p [class]="kpiSecondary">{{ v.emissionFactor === null ? noEmissionFactor : figureNotAvailable }}</p>
              }
            </li>
            <li [class]="kpiTile" data-testid="kpi-eco-time">
              <p [class]="kpiLabel" [class.pr-28]="v.evidence.length > 0">
                <span data-testid="kpi-label">Confirmed Eco time</span><span class="sr-only">: </span>
              </p>
              @if (v.ecoHours; as hours) {
                <p class="mt-2 text-2xl font-bold whitespace-nowrap text-text tabular-nums md:text-3xl" data-testid="kpi-value">
                  {{ hours }} h
                </p>
                <p [class]="kpiSecondary">Sum over {{ v.roomsLabel }}</p>
              } @else {
                <p [class]="kpiNotAvailable" data-testid="kpi-value">Not available</p>
                <p [class]="kpiSecondary">{{ figureNotAvailable }}</p>
              }
              <span class="absolute top-4 right-4 flex gap-1 lg:top-6 lg:right-6">
                @for (e of v.evidence; track e) {
                  <app-evidence-badge [evidence]="e" />
                }
              </span>
            </li>
            <li [class]="kpiTile" data-testid="kpi-room-hours">
              <p [class]="kpiLabel" [class.pr-28]="v.evidence.length > 0">
                <span data-testid="kpi-label">Room-hours recovered</span><span class="sr-only">: </span>
              </p>
              @if (v.recoveredHours; as hours) {
                <p class="mt-2 text-2xl font-bold whitespace-nowrap text-text tabular-nums md:text-3xl" data-testid="kpi-value">
                  {{ hours }} h
                </p>
                <p [class]="kpiSecondary">{{ v.releasedText ?? figureNotAvailable }}</p>
              } @else {
                <p [class]="kpiNotAvailable" data-testid="kpi-value">Not available</p>
                <p [class]="kpiSecondary">{{ figureNotAvailable }}</p>
              }
              <span class="absolute top-4 right-4 flex gap-1 lg:top-6 lg:right-6">
                @for (e of v.evidence; track e) {
                  <app-evidence-badge [evidence]="e" />
                }
              </span>
            </li>
          </ul>
          @if (v.showEmptyNote) {
            <p class="mt-3 flex items-start gap-2 text-sm text-text" data-testid="sus-empty-note">
              <app-icon name="info" class="mt-0.5 text-info" /><span
                >No confirmed Eco time yet today.{{ v.emptyNoteHint ? ' ' + v.emptyNoteHint : '' }}</span
              >
            </p>
          }
        </section>

        <section
          class="mt-6 rounded-lg bg-surface p-4 text-base text-text shadow-sm lg:p-6"
          aria-labelledby="sus-calc-heading"
          data-testid="sus-calculation"
        >
          <h2 id="sus-calc-heading" class="text-xl font-semibold">How the estimate is calculated</h2>
          <p class="mt-3 font-mono break-words">kWh_est = Σ rooms (Eco hours × room power delta kW)</p>
          @if (v.emissionFactor !== null) {
            <p class="font-mono break-words">CO2e_est = kWh_est × emission factor</p>
          }
          <p class="mt-3">In words: for each room, confirmed Eco hours × its power delta, added up.</p>
          <p class="mt-2">
            Only confirmed Eco time is counted: from the indicator's confirmation until the room's next mode change.
            Pending and Unconfirmed commands count 0 h.
          </p>
          <h3 class="mt-4 text-lg font-semibold">Assumptions</h3>
          <ul class="mt-2 list-disc space-y-1 pl-6" data-testid="sus-assumptions">
            @for (line of v.assumptions; track line) {
              <li>{{ line }}</li>
            }
          </ul>
        </section>

        <section class="mt-6" aria-labelledby="sus-rooms-heading">
          <h2 id="sus-rooms-heading" class="text-xl font-semibold">
            {{ v.allSimulated ? 'Rooms with a simulated indicator' : 'Rooms with an indicator' }} ({{ v.roomCount }})
          </h2>
          <!-- md and up: table -->
          <div class="mt-3 hidden rounded-lg bg-surface shadow-sm md:block">
            <table class="w-full text-left" data-testid="sus-table">
              <caption class="sr-only">Confirmed Eco time and estimated energy per room, today</caption>
              <thead class="bg-surface-muted text-sm">
                <tr>
                  <th scope="col" class="px-4 py-3 font-semibold">Room</th>
                  <th scope="col" class="px-4 py-3 font-semibold">Mode now</th>
                  <th scope="col" class="px-4 py-3 text-right font-semibold">Confirmed Eco time (h)</th>
                  <th scope="col" class="px-4 py-3 text-right font-semibold">Power delta (kW)</th>
                  <th scope="col" class="px-4 py-3 text-right font-semibold">Estimate (kWh)</th>
                </tr>
              </thead>
              <tbody>
                @for (row of v.rows; track row.roomId) {
                  <tr class="border-t border-border" data-testid="sus-row" [attr.data-room]="row.roomId">
                    <th scope="row" class="px-4 py-3 font-semibold">{{ row.name }}</th>
                    <td class="px-4 py-3">
                      <span class="flex flex-wrap items-center gap-x-2 gap-y-1"><app-mode-value [mode]="row.mode" /></span>
                    </td>
                    <td class="px-4 py-3 text-right whitespace-nowrap tabular-nums">{{ row.ecoHours ?? notAvailable }}</td>
                    <td class="px-4 py-3 text-right whitespace-nowrap tabular-nums">{{ row.powerDelta ?? notAvailable }}</td>
                    <td class="px-4 py-3 text-right whitespace-nowrap tabular-nums">{{ row.kwh ?? notAvailable }}</td>
                  </tr>
                }
              </tbody>
              <tfoot>
                <tr class="border-t-2 border-border-strong" data-testid="sus-total">
                  <th scope="row" class="px-4 py-3 font-semibold">Total ({{ v.roomsLabel }})</th>
                  <td class="px-4 py-3"></td>
                  <td class="px-4 py-3 text-right font-semibold whitespace-nowrap tabular-nums">
                    {{ v.ecoHours ?? notAvailable }}
                  </td>
                  <td class="px-4 py-3"></td>
                  <td class="px-4 py-3 text-right font-semibold whitespace-nowrap tabular-nums">
                    {{ v.kwh ?? notAvailable }}
                  </td>
                </tr>
              </tfoot>
            </table>
          </div>
          <!-- below md: cards -->
          <ul class="mt-3 space-y-3 md:hidden" data-testid="sus-cards">
            @for (row of v.rows; track row.roomId) {
              <li class="rounded-lg bg-surface p-4 shadow-sm">
                <h3 class="text-lg font-semibold">{{ row.name }}</h3>
                <dl class="mt-2 grid grid-cols-[auto_1fr] gap-x-3 gap-y-2">
                  <dt class="text-sm text-text-muted">Mode now</dt>
                  <dd class="flex flex-wrap items-center gap-x-2 gap-y-1"><app-mode-value [mode]="row.mode" /></dd>
                  <dt class="text-sm text-text-muted">Confirmed Eco time</dt>
                  <dd class="whitespace-nowrap tabular-nums">{{ row.ecoHours !== null ? row.ecoHours + ' h' : notAvailable }}</dd>
                  <dt class="text-sm text-text-muted">Power delta</dt>
                  <dd class="whitespace-nowrap tabular-nums">{{ row.powerDelta !== null ? row.powerDelta + ' kW' : notAvailable }}</dd>
                  <dt class="text-sm text-text-muted">Estimate</dt>
                  <dd class="whitespace-nowrap tabular-nums">{{ row.kwh !== null ? row.kwh + ' kWh' : notAvailable }}</dd>
                </dl>
              </li>
            }
          </ul>
          <p class="mt-3 font-medium tabular-nums md:hidden" data-testid="sus-cards-total">
            Total ({{ v.roomsLabel }}): {{ v.ecoHours !== null ? v.ecoHours + ' h' : notAvailable }} · Estimate
            {{ v.kwh !== null ? v.kwh + ' kWh' : notAvailable }}
          </p>
          @for (note of noIndicatorNotes(); track note) {
            <p class="mt-3 text-sm text-text-muted" data-testid="sus-no-indicator">{{ note }}</p>
          }
        </section>
      } @else {
        <div class="mt-6" aria-busy="true" data-testid="sus-loading">
          <span class="sr-only">Loading sustainability figures…</span>
          @if (showSkeleton()) {
            <div aria-hidden="true">
              <div class="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
                @for (i of skeletonTiles; track i) {
                  <div class="rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                    <div class="sp-skeleton h-4 w-1/2"></div>
                    <div class="sp-skeleton mt-3 h-8 w-2/3"></div>
                    <div class="sp-skeleton mt-2 h-4 w-3/4"></div>
                  </div>
                }
              </div>
              <div class="mt-6 rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                @for (i of skeletonLines; track i) {
                  <div class="sp-skeleton mt-2 h-4 w-full"></div>
                }
              </div>
              <div class="mt-6 space-y-2">
                @for (i of skeletonRows; track i) {
                  <div class="sp-skeleton h-10 w-full"></div>
                }
              </div>
            </div>
          }
        </div>
      }
    }
  `,
})
export class SustainabilityPage {
  private readonly api = inject(SpacePulseApi);
  private readonly announcer = inject(Announcer);
  private readonly ecoTimers = inject(EcoTimersService);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');
  private readonly refreshNotice = viewChild<ElementRef<HTMLElement>>('refreshNotice');

  protected readonly kpiTile = KPI_TILE;
  protected readonly kpiLabel = KPI_LABEL;
  protected readonly kpiSecondary = KPI_SECONDARY;
  protected readonly kpiNotAvailable = KPI_NOT_AVAILABLE;
  protected readonly notAvailable = 'Not available';
  protected readonly figureNotAvailable = FIGURE_NOT_AVAILABLE;
  protected readonly noEmissionFactor = NO_EMISSION_FACTOR;
  protected readonly refreshClasses = `${BTN_SECONDARY} min-h-11 w-full min-w-36 md:min-h-8 md:w-auto`;
  protected readonly tryAgainClasses = `${BTN_SECONDARY} min-h-11 md:min-h-8`;
  protected readonly skeletonTiles = [1, 2, 3, 4];
  protected readonly skeletonLines = [1, 2, 3];
  protected readonly skeletonRows = [1, 2, 3, 4, 5, 6];

  private readonly data = signal<SustainabilityToday | null>(null);
  private readonly allRooms = signal<readonly Room[] | null>(null);
  protected readonly loadState = signal<'loading' | 'ready' | 'error'>('loading');
  /** A user-initiated first load ("Try again" of the load error) is in flight. */
  protected readonly loading = signal(true);
  /** Manual Refresh / refresh "Try again" in flight. */
  protected readonly refreshing = signal(false);
  protected readonly refreshFailed = signal(false);
  protected readonly forbidden = signal(false);
  protected readonly showSkeleton = signal(false);
  protected readonly errorAnnounceSeq = signal<number | null>(null);

  protected readonly view = computed<SustainabilityView | null>(() => {
    const data = this.data();
    return data ? deriveSustainability(data) : null;
  });
  protected readonly noIndicatorNotes = computed(() => {
    const data = this.data();
    return data ? noIndicatorNotes(this.allRooms(), data) : [];
  });

  private readonly loads$ = new Subject<LoadMode>();
  private inFlight = false;
  /** A manual refresh was requested while another request was in flight: announce its result. */
  private manualPending = false;
  private failureAnnounced = false;
  private announceCounter = 0;
  private lastAttemptAt = 0;

  constructor() {
    const simulation = inject(SimulationIndicator);
    const unregister = simulation.register(computed(() => this.view()?.evidence.includes('SIMULATED') ?? false));
    const skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);
    this.destroyRef.onDestroy(() => {
      unregister();
      clearTimeout(skeletonTimer);
    });

    this.loads$
      .pipe(
        exhaustMap((mode) => (this.forbidden() ? EMPTY : this.fetch().pipe(map((outcome) => ({ mode, outcome }))))),
        takeUntilDestroyed(),
      )
      .subscribe(({ mode, outcome }) => this.apply(mode, outcome));

    // R1 once: names of rooms without an indicator for the "Atlas: no sensor …" note (failure ⇒ no note).
    this.api
      .getRooms()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(),
      )
      .subscribe((rooms) => this.allRooms.set(rooms));

    // US-023-AC8: refresh every 30 s while the tab is visible; on becoming visible after > 30 s → immediately.
    interval(REFRESH_INTERVAL_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => {
        if (!this.hidden()) this.load('auto');
      });
    if (typeof document !== 'undefined') {
      const onVisibility = () => {
        if (!this.hidden() && Date.now() - this.lastAttemptAt >= REFRESH_INTERVAL_MS) this.load('auto');
      };
      document.addEventListener('visibilitychange', onVisibility);
      this.destroyRef.onDestroy(() => document.removeEventListener('visibilitychange', onVisibility));
    }

    this.load('initial');
  }

  protected refresh(): void {
    if (this.refreshing()) return;
    this.load('manual');
  }

  protected load(mode: LoadMode): void {
    if (this.forbidden()) return;
    const userInitiated = mode === 'manual' || mode === 'refresh-retry';
    if (userInitiated) this.refreshing.set(true);
    if (mode === 'retry') this.loading.set(true);
    if (this.inFlight) {
      // No double request: the running request's result answers the user action.
      if (userInitiated) this.manualPending = true;
      return;
    }
    this.inFlight = true;
    this.lastAttemptAt = Date.now();
    this.loads$.next(mode);
  }

  /** Focus is *currently* inside the refresh-error notice (checked before the notice is removed). */
  private focusInRefreshNotice(): boolean {
    const notice = this.refreshNotice()?.nativeElement;
    if (!notice || typeof document === 'undefined') return false;
    const active = document.activeElement;
    return active !== null && notice.contains(active);
  }

  private hidden(): boolean {
    return typeof document !== 'undefined' && document.visibilityState === 'hidden';
  }

  private fetch(): Observable<Outcome> {
    return this.api.getSustainabilityToday().pipe(
      map((data): Outcome => (isSustainabilityToday(data) ? { ok: true, data } : { ok: false, error: null })),
      catchError((err: unknown) => of<Outcome>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(mode: LoadMode, outcome: Outcome): void {
    this.inFlight = false;
    const announceResult = mode === 'manual' || mode === 'refresh-retry' || this.manualPending;
    this.manualPending = false;
    this.refreshing.set(false);
    this.loading.set(false);

    if (outcome.ok) {
      const focusInNotice = this.refreshFailed() && this.focusInRefreshNotice();
      this.data.set(outcome.data);
      this.ecoTimers.apply(outcome.data.ecoTimers);
      this.loadState.set('ready');
      this.refreshFailed.set(false);
      this.failureAnnounced = false;
      this.errorAnnounceSeq.set(null);
      const view = this.view();
      if (announceResult && view) this.announcer.announce(`Figures updated as of ${view.asOfText}.`);
      if (focusInNotice) {
        // The notice (with the focused "Try again") disappears: move focus to the h1 instead of losing it.
        afterNextRender(() => this.heading()?.nativeElement.focus(), { injector: this.injector });
      }
      return;
    }

    const error = outcome.error;
    if (error?.kind === 'unauthorized') return; // shell 401 flow (interceptor → sign-in)
    if (error?.kind === 'forbidden') {
      this.forbidden.set(true); // US-023-AC1: Not permitted in place
      return;
    }
    if (this.data() === null) {
      this.loadState.set('error');
      // PageAlert rule: role="alert" only after a failed "Try again".
      this.errorAnnounceSeq.set(mode === 'retry' ? ++this.announceCounter : null);
      return;
    }
    // Refresh failed: keep the last figures and their "As of"; announce once per failure streak.
    this.refreshFailed.set(true);
    if (!this.failureAnnounced) {
      this.failureAnnounced = true;
      const view = this.view();
      this.announcer.announce(`Couldn't refresh the figures. Showing figures as of ${view?.asOfText ?? ''}.`);
    }
  }
}
