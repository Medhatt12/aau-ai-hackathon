import { Location } from '@angular/common';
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
import { Title } from '@angular/platform-browser';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, forkJoin, interval, map, Observable, of, Subject, switchMap } from 'rxjs';
import { Room, ScheduleItem } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { AuthService } from '../../core/auth/auth.service';
import { ConnectionService } from '../../core/connection/connection.service';
import { ApiError, asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import {
  addDays,
  formatLocalDate,
  formatOrgClock,
  formatOrgDate,
  formatOrgRange,
  LocalDate,
  localDateOf,
  parseLocalDate,
} from '../../shared/time/org-time';
import { BTN_SECONDARY, BTN_SECONDARY_DANGER, INPUT, LINK } from '../../shared/ui/button-classes';
import { Icon, IconName } from '../../shared/ui/icon';
import { PageAlert } from '../../shared/ui/page-alert';
import { CancelBookingDialog } from '../bookings/cancel-booking-dialog';
import { equipmentLabel, HORIZON_DAYS } from './search';
import { buildSchedule, canCancelOnBehalf, ScheduleSegment, scheduleWindow } from './schedule';

/** Re-evaluation interval for time-dependent UI (Cancel disappears at start, US-006-AC4). */
export const TICK_MS = 30_000;
const SKELETON_DELAY_MS = 300;
/** Quiet period after the last `change` of the Date field before the day is loaded (UX-F2-03). */
export const DATE_COMMIT_DELAY_MS = 600;

type LoadMode = 'initial' | 'date' | 'retry' | 'background';

type Outcome =
  | { readonly ok: true; readonly items: ScheduleItem[]; readonly catalog: Room[] | null }
  | { readonly ok: false; readonly error: ApiError };

interface OnBehalfCancel {
  readonly bookingId: string;
  readonly heading: string;
  readonly summary: string;
  readonly bookerName: string | null;
}

const SEGMENT_ICON: Readonly<Record<ScheduleSegment['kind'], IconName>> = {
  available: 'calendar',
  booked: 'lock',
  own: 'user',
};

/**
 * Room schedule (`/rooms/:roomId?date=`) — room-discovery-and-booking.md v2 §6, US-003-AC6, US-006-AC3 (FM).
 * Other users' bookings show "Booked 10:00–11:00" only (the server omits names/titles, BR-009); own bookings
 * use the server `isOwn` flag. No booking from this page in ITER-01.
 */
@Component({
  selector: 'app-room-schedule-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, RouterLink, CancelBookingDialog],
  host: { class: 'block sp-route-fade' },
  template: `
    @if (!notFound()) {
      <a
        [routerLink]="'/rooms'"
        [queryParams]="backParams()"
        [class]="link + ' mb-2 inline-flex min-h-11 items-center gap-1'"
        data-testid="back-to-results"
        ><app-icon name="arrow-left" />Back to results</a
      >
    }
    <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">{{ heading() }}</h1>

    @if (notFound()) {
      <section class="mt-4 max-w-xl rounded-lg bg-surface p-6 shadow-sm" data-testid="room-not-found">
        <p class="text-text">This room doesn't exist or was removed.</p>
        <a routerLink="/rooms" [class]="link + ' mt-2 inline-flex min-h-11 items-center'">Go to rooms</a>
      </section>
    } @else {
      <div class="max-w-3xl">
        @if (room(); as r) {
          <p class="mt-1 text-text-muted" data-testid="room-facts">{{ facts() }}</p>
        }

        <div class="mt-6 flex flex-wrap items-end gap-3">
          <button
            #prevButton
            type="button"
            [class]="secondary + ' min-h-11 md:min-h-10'"
            [disabled]="atMin()"
            (click)="step(-1)"
          >
            <app-icon name="chevron-left" />Previous day
          </button>
          <div>
            <label for="schedule-date" class="font-medium">Date</label>
            <input
              #dateInput
              id="schedule-date"
              type="date"
              [min]="minDate"
              [max]="maxDate"
              [value]="date()"
              [class]="inputClass + ' mt-1 w-44'"
              [attr.aria-invalid]="dateError() ? 'true' : null"
              [attr.aria-describedby]="dateError() || atMin() || atMax() ? 'schedule-bounds' : null"
              (change)="onDateInput(dateInput)"
              (blur)="commitDate(dateInput)"
              (keydown.enter)="commitDate(dateInput)"
            />
          </div>
          <button
            #nextButton
            type="button"
            [class]="secondary + ' min-h-11 md:min-h-10'"
            [disabled]="atMax()"
            (click)="step(1)"
          >
            Next day<app-icon name="chevron-right" />
          </button>
        </div>
        @if (dateError()) {
          <p id="schedule-bounds" class="mt-2 flex items-start gap-1 text-sm text-danger" data-testid="schedule-date-error">
            <app-icon name="circle-alert" class="mt-0.5" />Schedules are shown from today up to 14 days ahead.
          </p>
        } @else if (atMin() || atMax()) {
          <p id="schedule-bounds" class="mt-2 text-sm text-text-muted">
            Schedules are shown from today up to 14 days ahead.
          </p>
        }

        <section class="mt-6" aria-labelledby="schedule-heading" [attr.aria-busy]="loading() || null">
          <h2 #scheduleHeading id="schedule-heading" tabindex="-1" class="text-xl font-semibold">
            Schedule for {{ dateLabel() }}
          </h2>
          @if (disconnected() && checkedAt(); as at) {
            <p class="text-sm text-text-muted tabular-nums" data-testid="schedule-checked-at">Checked at {{ at }}</p>
          }

          @if (error(); as message) {
            <app-page-alert
              class="mt-4 block"
              [message]="message"
              actionLabel="Try again"
              [announceSeq]="errorAnnounceSeq()"
              [busy]="loading()"
              (action)="retry()"
            />
          }

          @if (loading() && !view()) {
            <span class="sr-only">Loading schedule…</span>
            @if (showSkeleton()) {
              <div class="mt-4 space-y-2" aria-hidden="true">
                @for (i of skeletonRows; track i) {
                  <div class="sp-skeleton h-12 w-full"></div>
                }
              </div>
            }
          }

          @if (view(); as v) {
            @if (v.dayOver) {
              <p class="mt-4 text-text" data-testid="day-over">No bookable time left today.</p>
            } @else {
              @if (v.earlierPassed) {
                <p class="mt-2 text-sm text-text-muted">Earlier times today have passed.</p>
              }
              <ol class="mt-3 rounded-lg bg-surface shadow-sm" data-testid="schedule-list">
                @for (seg of v.segments; track seg.key) {
                  <li
                    class="flex min-h-12 flex-col gap-2 border-b border-border px-4 py-3 last:border-b-0 sm:flex-row sm:items-center sm:justify-between"
                    [attr.data-kind]="seg.kind"
                    data-testid="schedule-row"
                  >
                    <div class="min-w-0">
                      <p
                        class="flex items-center gap-2"
                        [class]="seg.kind === 'available' ? 'text-text-muted' : 'font-medium text-text'"
                      >
                        <app-icon [name]="icon(seg)" />
                        <span
                          >{{ seg.prefix }} <span class="whitespace-nowrap tabular-nums">{{ seg.range }}</span></span
                        >
                      </p>
                      @if (seg.details; as details) {
                        <p class="mt-1 pl-6 text-sm break-words text-text-muted" data-testid="schedule-details">
                          {{ details }}
                        </p>
                      }
                    </div>
                    @if (seg.item && canCancel(seg.item)) {
                      <button
                        type="button"
                        [class]="dangerSecondary + ' min-h-11 w-full shrink-0 sm:min-h-8 sm:w-auto sm:px-3 sm:text-sm'"
                        [attr.data-cancel-booking]="seg.item.bookingId"
                        (click)="openCancel(seg)"
                      >
                        Cancel booking<span class="sr-only">, {{ seg.label }}</span>
                      </button>
                    }
                  </li>
                }
              </ol>
              @if (v.hasOwn) {
                <p class="mt-4 text-text">
                  To change your own bookings, go to
                  <a routerLink="/bookings" [class]="link">My bookings</a>.
                </p>
              }
            }
          }
        </section>
      </div>
    }

    @if (cancelTarget(); as c) {
      <app-cancel-booking-dialog
        variant="on-behalf"
        [bookingId]="c.bookingId"
        [heading]="c.heading"
        [summary]="c.summary"
        [bookerName]="c.bookerName"
        (cancelled)="onCancelled()"
        (closed)="onCancelClosed()"
        (reload)="load('background')"
      />
    }
  `,
})
export class RoomSchedulePage {
  private readonly api = inject(SpacePulseApi);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly titleService = inject(Title);
  private readonly announcer = inject(Announcer);
  private readonly connection = inject(ConnectionService);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  private readonly scheduleHeading = viewChild<ElementRef<HTMLElement>>('scheduleHeading');
  private readonly dateInput = viewChild<ElementRef<HTMLInputElement>>('dateInput');

  protected readonly link = LINK;
  protected readonly inputClass = INPUT;
  protected readonly secondary = BTN_SECONDARY;
  protected readonly dangerSecondary = BTN_SECONDARY_DANGER;
  protected readonly skeletonRows = [1, 2, 3, 4];

  private readonly roomId: string;
  protected readonly minDate: LocalDate;
  protected readonly maxDate: LocalDate;
  protected readonly date = signal<LocalDate>('');
  protected readonly backParams = signal<Record<string, string> | null>(null);

  protected readonly room = signal<Room | null>(null);
  private readonly items = signal<readonly ScheduleItem[] | null>(null);
  private readonly itemsDate = signal<LocalDate>('');
  protected readonly notFound = signal(false);
  protected readonly loading = signal(false);
  protected readonly showSkeleton = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorAnnounceSeq = signal<number | null>(null);
  protected readonly checkedAt = signal<string | null>(null);
  protected readonly cancelTarget = signal<OnBehalfCancel | null>(null);
  private readonly now = signal(new Date());

  private announceCounter = 0;
  private catalog: Room[] | null = null;
  private readonly loads$ = new Subject<{ readonly date: LocalDate; readonly mode: LoadMode }>();
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;
  private dateCommitTimer: ReturnType<typeof setTimeout> | undefined;
  /** A complete date outside today … +14 is in the Date field (UX-F2-03). */
  protected readonly dateError = signal(false);

  protected readonly heading = computed(() => {
    if (this.notFound()) return 'Room not found';
    return this.room()?.name ?? 'Room schedule';
  });
  protected readonly facts = computed(() => {
    const r = this.room();
    if (!r) return '';
    const equipment = r.equipment.map(equipmentLabel);
    return [`Capacity ${r.capacity}`, ...equipment].join(' · ');
  });
  protected readonly dateLabel = computed(() => formatLocalDate(this.date()));
  protected readonly atMin = computed(() => this.date() <= this.minDate);
  protected readonly atMax = computed(() => this.date() >= this.maxDate);
  protected readonly disconnected = computed(() => {
    const state = this.connection.state();
    return state === 'offline' || state === 'unreachable';
  });
  protected readonly view = computed(() => {
    const items = this.items();
    return items === null ? null : buildSchedule(items, this.itemsDate(), this.now());
  });

  constructor() {
    const now = new Date();
    this.minDate = localDateOf(now);
    this.maxDate = addDays(this.minDate, HORIZON_DAYS);
    this.roomId = this.route.snapshot.paramMap.get('roomId') ?? '';
    const requested = this.route.snapshot.queryParamMap.get('date');
    const inRange = requested !== null && !!parseLocalDate(requested) && requested >= this.minDate && requested <= this.maxDate;
    this.date.set(inRange ? requested : this.minDate);
    this.backParams.set(readBackState(this.router, inject(Location)));

    this.destroyRef.onDestroy(() => {
      clearTimeout(this.skeletonTimer);
      clearTimeout(this.dateCommitTimer);
    });
    interval(TICK_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.now.set(new Date()));

    this.loads$
      .pipe(
        switchMap((req) => this.fetch(req.date).pipe(map((outcome) => ({ req, outcome })))),
        takeUntilDestroyed(),
      )
      .subscribe(({ req, outcome }) => this.apply(req.date, req.mode, outcome));

    this.load('initial');
  }

  protected icon(seg: ScheduleSegment): IconName {
    return SEGMENT_ICON[seg.kind];
  }

  protected canCancel(item: ScheduleItem): boolean {
    return canCancelOnBehalf(item, this.auth.user()?.role, this.now());
  }

  protected step(days: number): void {
    const next = addDays(this.date(), days);
    if (next < this.minDate || next > this.maxDate) return;
    this.changeDate(next);
    // A stepper that just became disabled would drop focus to <body>: keep it on the date field.
    if (next === this.minDate || next === this.maxDate) {
      afterNextRender(() => this.dateInput()?.nativeElement.focus(), { injector: this.injector });
    }
  }

  /**
   * Schedule Date field (UX-F2-03). Chromium fires `change` per segment while a date is typed, so `change` only
   * validates and schedules a commit; blur / Enter commit at once. Partial values (empty `value`) do nothing;
   * a complete date outside today … +14 keeps the user's value and shows the bounds text as a field error.
   * Only a complete, in-range date that differs from the shown day loads (and is announced) — once.
   */
  protected onDateInput(input: HTMLInputElement): void {
    clearTimeout(this.dateCommitTimer);
    if (this.validateDate(input.value) !== 'valid') return;
    this.dateCommitTimer = setTimeout(() => this.commitDate(input), DATE_COMMIT_DELAY_MS);
  }

  protected commitDate(input: HTMLInputElement): void {
    clearTimeout(this.dateCommitTimer);
    const value = input.value;
    if (this.validateDate(value) === 'valid' && value !== this.date()) this.changeDate(value);
  }

  private validateDate(value: string): 'partial' | 'out-of-range' | 'valid' {
    if (!parseLocalDate(value)) return 'partial'; // incomplete entry: keep the last error state
    const inRange = value >= this.minDate && value <= this.maxDate;
    this.dateError.set(!inRange);
    return inRange ? 'valid' : 'out-of-range';
  }

  protected retry(): void {
    this.load('retry');
  }

  protected load(mode: LoadMode): void {
    // A background reload must never cancel (switchMap) a user load and leave the skeleton stuck (CR-F2-05);
    // the user load in flight returns fresh data anyway (same rule as rooms-page `backgroundRefresh`).
    if (mode === 'background' && this.loading()) return;
    if (mode !== 'background') {
      this.loading.set(true);
      this.showSkeleton.set(false);
      clearTimeout(this.skeletonTimer);
      this.skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);
    }
    if (mode === 'date') {
      this.items.set(null);
      this.error.set(null);
    }
    this.loads$.next({ date: this.date(), mode });
  }

  protected openCancel(seg: ScheduleSegment): void {
    const item = seg.item;
    if (!item?.bookingId) return;
    const name = item.bookerDisplayName ?? null;
    const summaryParts = [this.room()?.name ?? this.roomId, `${formatOrgDate(item.startUtc)}, ${formatOrgRange(item.startUtc, item.endUtc)}`];
    if (item.title) summaryParts.push(item.title);
    this.cancelTarget.set({
      bookingId: item.bookingId,
      heading: name ? `Cancel ${name}'s booking?` : 'Cancel this booking?',
      summary: summaryParts.join(' · '),
      bookerName: name,
    });
  }

  protected onCancelled(): void {
    this.cancelTarget.set(null);
    this.load('background');
    this.announcer.announce('Booking cancelled. Reason recorded.');
    afterNextRender(() => this.scheduleHeading()?.nativeElement.focus(), { injector: this.injector });
  }

  protected onCancelClosed(): void {
    const target = this.cancelTarget();
    if (!target) return; // duplicate close request (UX-F2-02): focus was already returned
    this.cancelTarget.set(null);
    afterNextRender(
      () => {
        const button = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-cancel-booking]')).find(
          (b) => b.dataset['cancelBooking'] === target.bookingId,
        );
        (button ?? this.scheduleHeading()?.nativeElement)?.focus();
      },
      { injector: this.injector },
    );
  }

  private changeDate(date: LocalDate): void {
    clearTimeout(this.dateCommitTimer);
    this.dateError.set(false);
    this.date.set(date);
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { date },
      replaceUrl: true,
      state: this.backParams() ? { search: this.backParams() } : undefined,
    });
    this.load('date');
  }

  private fetch(date: LocalDate): Observable<Outcome> {
    const catalog$: Observable<Room[] | null> = this.catalog
      ? of(this.catalog)
      : this.api.getRooms().pipe(catchError(() => of(null)));
    const { fromUtc, toUtc } = scheduleWindow(date);
    return forkJoin({ items: this.api.getSchedule(this.roomId, fromUtc, toUtc), catalog: catalog$ }).pipe(
      map(({ items, catalog }): Outcome => ({ ok: true, items, catalog })),
      catchError((err: unknown) => of<Outcome>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(date: LocalDate, mode: LoadMode, outcome: Outcome): void {
    if (mode !== 'background') {
      clearTimeout(this.skeletonTimer);
      this.loading.set(false);
      this.showSkeleton.set(false);
    }
    if (outcome.ok && outcome.catalog) {
      this.catalog = outcome.catalog;
      const room = outcome.catalog.find((r) => r.roomId === this.roomId) ?? null;
      if (!room) {
        this.setNotFound();
        return;
      }
      this.room.set(room);
      this.titleService.setTitle(`${room.name} schedule — SpacePulse`);
    }

    if (outcome.ok) {
      this.now.set(new Date());
      this.items.set(outcome.items);
      this.itemsDate.set(date);
      this.checkedAt.set(formatOrgClock(new Date()));
      this.error.set(null);
      this.errorAnnounceSeq.set(null);
      if (mode === 'date') this.announcer.announce(`Schedule for ${formatLocalDate(date)} loaded.`);
      if (mode === 'retry') {
        afterNextRender(() => this.scheduleHeading()?.nativeElement.focus(), { injector: this.injector });
      }
      return;
    }

    const err = outcome.error;
    if (err.kind === 'unauthorized') return;
    if (err.code === 'resource.not-found' || err.status === 404) {
      this.setNotFound();
      return;
    }
    if (mode === 'background' && this.items() !== null) return; // keep the last loaded schedule
    this.error.set(
      err.kind === 'rate-limited' ? 'Too many requests. Try again in a moment.' : "The schedule couldn't be loaded.",
    );
    this.errorAnnounceSeq.set(mode === 'retry' || mode === 'date' ? ++this.announceCounter : null);
  }

  private setNotFound(): void {
    this.notFound.set(true);
    this.items.set(null);
    this.titleService.setTitle('Room not found — SpacePulse');
  }
}

/** Search query remembered by "View schedule" (router state) → "Back to results" restores it (§2). */
function readBackState(router: Router, location: Location): Record<string, string> | null {
  const state = router.currentNavigation()?.extras.state ?? (location.getState() as Record<string, unknown> | null);
  const search = state?.['search'];
  if (typeof search !== 'object' || search === null) return null;
  const result: Record<string, string> = {};
  for (const key of ['date', 'start', 'end', 'people']) {
    const value = (search as Record<string, unknown>)[key];
    if (typeof value === 'string') result[key] = value;
  }
  return Object.keys(result).length > 0 ? result : null;
}
