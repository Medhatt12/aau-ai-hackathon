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
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, EMPTY, forkJoin, map, Observable, of, Subject, switchMap } from 'rxjs';
import { Booking, Room } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { ApiError, asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { addDays, formatMinutesRange, formatOrgClock, localDateOf, orgCity } from '../../shared/time/org-time';
import { BTN_GHOST, BTN_PRIMARY, INPUT, LINK } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { PageAlert } from '../../shared/ui/page-alert';
import { RATE_LIMIT_COOLDOWN_MS } from '../bookings/dialog-errors';
import { bookedSummary, BookingDialog, BookingDialogClose } from './booking-dialog';
import {
  announcementText,
  emptyCopy,
  END_OPTIONS,
  equipmentText,
  FieldErrors,
  formFromParams,
  HORIZON_DAYS,
  partitionResults,
  queryParamsOf,
  revalidate,
  searchHint,
  SearchField,
  SearchForm,
  SearchQuery,
  SearchResults,
  shiftEnd,
  START_OPTIONS,
  summaryText,
  tooSmallText,
  validateSearch,
} from './search';

export const SKELETON_DELAY_MS = 300;
export { equipmentLabel } from './search';

/** initial = page load (not announced); user = Search / Refresh; retry = Try again; background = after booking/conflict. */
type SearchMode = 'initial' | 'user' | 'retry' | 'background';

interface SearchRun {
  readonly query: SearchQuery;
  readonly mode: SearchMode;
}

type Outcome =
  | { readonly ok: true; readonly available: Room[]; readonly catalog: Room[] | null }
  | { readonly ok: false; readonly error: ApiError };

interface SuccessNotice {
  readonly roomName: string;
  readonly summary: string;
}

const FIELD_IDS: Readonly<Record<SearchField, string>> = {
  date: 'search-date',
  start: 'search-start',
  end: 'search-end',
  people: 'search-people',
};

/**
 * Find a room (`/rooms`) — room-discovery-and-booking.md v2 §4–§5, US-003/US-004/US-005.
 * Search form → R2 (+ R1 cached) → Available rooms / Not available for this time / too-small note;
 * booking via BookingDialog. No live status anywhere on this page in ITER-01.
 */
@Component({
  selector: 'app-rooms-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, RouterLink, BookingDialog],
  host: { class: 'block sp-route-fade' },
  template: `
    <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Find a room</h1>

    @if (errorList().length > 0) {
      <div
        #summary
        tabindex="-1"
        role="group"
        aria-labelledby="search-error-summary-heading"
        class="mt-4 flex gap-2 rounded-md border-l-4 border-danger bg-surface p-3 shadow-sm"
        data-testid="error-summary"
      >
        <app-icon name="circle-alert" [size]="20" class="text-danger" />
        <div>
          <h2 id="search-error-summary-heading" class="font-semibold">There is a problem</h2>
          <ul>
            @for (item of errorList(); track item.field) {
              <li>
                <a [href]="'#' + item.id" [class]="link" (click)="focusField($event, item.id)">{{ item.message }}</a>
              </li>
            }
          </ul>
        </div>
      </div>
    }

    <form
      role="search"
      aria-labelledby="search-heading"
      aria-describedby="search-hint"
      novalidate
      class="mt-4"
      data-testid="search-form"
      (submit)="onSubmit($event)"
    >
      <h2 id="search-heading" class="sr-only">Search</h2>
      <div class="grid grid-cols-2 gap-x-4 gap-y-4 md:flex md:flex-wrap md:items-start">
        <div class="col-span-2 md:w-48">
          <label for="search-date" class="font-medium">Date</label>
          <input
            #dateInput
            id="search-date"
            type="date"
            [min]="minDate"
            [max]="maxDate"
            [value]="form().date"
            [class]="inputClass + ' mt-1'"
            [attr.aria-invalid]="fieldErrors().date ? 'true' : null"
            [attr.aria-describedby]="fieldErrors().date ? 'search-date-error' : null"
            (input)="setField('date', dateInput.value)"
            (change)="setField('date', dateInput.value); fieldChanged('date')"
            (blur)="fieldChanged('date')"
          />
          @if (fieldErrors().date; as msg) {
            <p id="search-date-error" class="mt-1 flex items-start gap-1 text-danger">
              <app-icon name="circle-alert" class="mt-1" />{{ msg }}
            </p>
          }
        </div>
        <div class="md:w-32">
          <label for="search-start" class="font-medium">Start</label>
          <select
            #startSelect
            id="search-start"
            [class]="inputClass + ' mt-1'"
            [attr.aria-invalid]="fieldErrors().start ? 'true' : null"
            [attr.aria-describedby]="fieldErrors().start ? 'search-start-error' : null"
            (change)="setStart(startSelect.value)"
            (blur)="fieldChanged('start')"
          >
            @for (t of startOptions(); track t) {
              <option [value]="t" [selected]="t === form().start">{{ t }}</option>
            }
          </select>
          @if (fieldErrors().start; as msg) {
            <p id="search-start-error" class="mt-1 flex items-start gap-1 text-danger">
              <app-icon name="circle-alert" class="mt-1" />{{ msg }}
            </p>
          }
        </div>
        <div class="md:w-32">
          <label for="search-end" class="font-medium">End</label>
          <select
            #endSelect
            id="search-end"
            [class]="inputClass + ' mt-1'"
            [attr.aria-invalid]="fieldErrors().end ? 'true' : null"
            [attr.aria-describedby]="fieldErrors().end ? 'search-end-error' : null"
            (change)="setField('end', endSelect.value); fieldChanged('end')"
            (blur)="fieldChanged('end')"
          >
            @for (t of endOptions(); track t) {
              <option [value]="t" [selected]="t === form().end">{{ t }}</option>
            }
          </select>
          @if (fieldErrors().end; as msg) {
            <p id="search-end-error" class="mt-1 flex items-start gap-1 text-danger">
              <app-icon name="circle-alert" class="mt-1" />{{ msg }}
            </p>
          }
        </div>
        <div class="col-span-2 md:w-auto">
          <label for="search-people" class="font-medium">People</label>
          <input
            #peopleInput
            id="search-people"
            type="number"
            inputmode="numeric"
            min="1"
            max="999"
            step="1"
            [value]="form().people"
            [class]="peopleClass"
            [attr.aria-invalid]="fieldErrors().people ? 'true' : null"
            [attr.aria-describedby]="fieldErrors().people ? 'search-people-error' : null"
            (input)="setField('people', peopleInput.value)"
            (change)="setField('people', peopleInput.value); fieldChanged('people')"
            (blur)="fieldChanged('people')"
          />
          @if (fieldErrors().people; as msg) {
            <p id="search-people-error" class="mt-1 flex items-start gap-1 text-danger">
              <app-icon name="circle-alert" class="mt-1" />{{ msg }}
            </p>
          }
        </div>
        <div class="col-span-2 md:w-auto md:pt-7">
          <button
            type="submit"
            [class]="primaryClass + ' min-h-12 w-full min-w-32 md:min-h-10 md:w-auto'"
            [attr.aria-busy]="pending() || null"
            data-testid="search-submit"
          >
            {{ pending() ? 'Searching…' : 'Search' }}
          </button>
        </div>
      </div>
    </form>
    <p id="search-hint" class="mt-3 text-sm text-text-muted">{{ hint() }}</p>

    @if (notice(); as n) {
      <section
        aria-labelledby="booking-notice-heading"
        class="sp-fade-in mt-6 flex gap-2 rounded-md border-l-4 border-success bg-surface p-4 shadow-sm"
        data-testid="booking-success"
      >
        <app-icon name="circle-check" [size]="20" class="mt-0.5 text-success" />
        <div class="min-w-0 flex-1">
          <h2 #noticeHeading id="booking-notice-heading" tabindex="-1" class="font-semibold">
            Booked: {{ n.roomName }}
          </h2>
          <p class="mt-1 break-words tabular-nums" data-testid="booking-success-summary">{{ n.summary }}</p>
          <a routerLink="/bookings" [class]="link + ' mt-1 inline-flex min-h-11 items-center'">View my bookings</a>
        </div>
        <button
          type="button"
          aria-label="Dismiss"
          class="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-text hover:bg-surface-muted"
          (click)="dismissNotice()"
        >
          <app-icon name="x" [size]="20" />
        </button>
      </section>
    }

    @if (showResultsArea()) {
      <section aria-labelledby="results-heading" class="mt-8" [attr.aria-busy]="pending() || null">
        <div class="flex flex-wrap items-center justify-between gap-x-4 gap-y-1">
          <h2 #resultsHeading id="results-heading" tabindex="-1" class="text-xl font-semibold">Available rooms</h2>
          <p class="flex items-center gap-1 text-sm text-text-muted" data-testid="freshness">
            @if (results() && checkedAt(); as at) {
              <span class="tabular-nums">Checked at {{ at }}</span><span aria-hidden="true">·</span>
            }
            <button
              type="button"
              aria-label="Refresh availability"
              [class]="ghostClass + ' min-h-11 px-2 md:min-h-8'"
              [attr.aria-busy]="pending() || null"
              data-testid="refresh"
              (click)="refresh()"
            >
              Refresh
            </button>
          </p>
        </div>

        @if (error(); as message) {
          <app-page-alert
            class="mt-4 block"
            [message]="message"
            [actionLabel]="retryable() ? 'Try again' : null"
            [announceSeq]="errorAnnounceSeq()"
            [busy]="pending()"
            (action)="retry()"
          />
        }

        @if (pending() && !results() && !error()) {
          <span class="sr-only">Loading rooms…</span>
          @if (showSkeleton()) {
            <ul class="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-hidden="true" data-testid="skeleton">
              @for (i of skeletonItems; track i) {
                <li class="rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                  <div class="sp-skeleton h-6 w-1/2"></div>
                  <div class="sp-skeleton mt-3 h-4 w-1/3"></div>
                  <div class="sp-skeleton mt-2 h-4 w-2/3"></div>
                  <div class="sp-skeleton mt-4 h-10 w-full"></div>
                </li>
              }
            </ul>
          }
        }

        @if (results(); as r) {
          @if (resultsQuery(); as q) {
            <p class="mt-1 text-text tabular-nums" data-testid="result-summary">{{ summary() }}</p>

            @if (r.available.length > 0) {
              <ul class="mt-4 grid gap-4 md:grid-cols-2 xl:grid-cols-3" data-testid="available-rooms">
                @for (room of r.available; track room.roomId) {
                  <li>
                    <article
                      class="flex h-full flex-col rounded-lg bg-surface p-4 shadow-sm lg:p-6"
                      data-testid="room-card"
                    >
                      <h3 class="text-lg font-medium text-text">{{ room.name }}</h3>
                      <p class="mt-2 flex items-center gap-2 text-sm text-text-muted">
                        <app-icon name="users" />Capacity {{ room.capacity }}
                      </p>
                      <p class="mt-1 text-sm text-text-muted">{{ equipment(room) }}</p>
                      <p class="mt-2 flex items-center gap-2 text-text">
                        <app-icon name="calendar-check" class="text-text-muted" /><span
                          >Available <span class="whitespace-nowrap tabular-nums">{{ range() }}</span></span
                        >
                      </p>
                      <div class="mt-auto flex flex-col gap-2 pt-4 md:flex-row md:items-center md:gap-4">
                        <button
                          type="button"
                          [class]="primaryClass + ' min-h-12 w-full md:min-h-10 md:w-auto'"
                          [attr.data-book-room]="room.roomId"
                          (click)="openBooking(room)"
                        >
                          Book {{ room.name }}
                        </button>
                        <a
                          [routerLink]="['/rooms', room.roomId]"
                          [queryParams]="{ date: q.date }"
                          [state]="scheduleState()"
                          [class]="link + ' inline-flex min-h-11 items-center'"
                          >View schedule<span class="sr-only"> for {{ room.name }}</span></a
                        >
                      </div>
                    </article>
                  </li>
                }
              </ul>
            } @else {
              <div class="mt-4 flex gap-3 rounded-lg bg-surface p-6 shadow-sm" data-testid="empty-state">
                <app-icon name="calendar-x" [size]="24" class="text-text-muted" />
                <div>
                  <p class="text-text" data-testid="empty-title">{{ empty().title }}</p>
                  @if (empty().hint; as emptyHint) {
                    <p class="mt-1 text-text-muted">{{ emptyHint }}</p>
                  }
                </div>
              </div>
            }

            @if (r.unavailable && r.unavailable.length > 0) {
              <h2 class="mt-8 text-xl font-semibold">Not available for this time</h2>
              <ul class="mt-2 divide-y divide-border" data-testid="unavailable-rooms">
                @for (room of r.unavailable; track room.roomId) {
                  <li class="flex min-h-11 flex-wrap items-center gap-x-1 py-1 text-text">
                    <span>{{ room.name }} · Capacity {{ room.capacity }} · </span>
                    <a
                      [routerLink]="['/rooms', room.roomId]"
                      [queryParams]="{ date: q.date }"
                      [state]="scheduleState()"
                      [class]="link + ' inline-flex min-h-11 items-center'"
                      >View schedule<span class="sr-only"> for {{ room.name }}</span></a
                    >
                  </li>
                }
              </ul>
            }

            @if (r.tooSmall) {
              <p class="mt-4 text-text-muted" data-testid="too-small">{{ tooSmall() }}</p>
            }
          }
        }
      </section>
    }

    @if (dialog(); as d) {
      <app-booking-dialog
        [room]="d.room"
        [query]="d.query"
        (booked)="onBooked($event)"
        (closed)="onDialogClosed($event)"
        (refresh)="backgroundRefresh()"
      />
    }
  `,
})
export class RoomsPage {
  private readonly api = inject(SpacePulseApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly announcer = inject(Announcer);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  private readonly summaryBox = viewChild<ElementRef<HTMLElement>>('summary');
  private readonly resultsHeading = viewChild<ElementRef<HTMLElement>>('resultsHeading');
  private readonly noticeHeading = viewChild<ElementRef<HTMLElement>>('noticeHeading');

  protected readonly inputClass = INPUT;
  protected readonly peopleClass = INPUT.replace('w-full', 'w-24') + ' mt-1';
  protected readonly primaryClass = BTN_PRIMARY;
  protected readonly ghostClass = BTN_GHOST;
  protected readonly link = LINK;
  protected readonly hint = computed(() => searchHint(orgCity()));
  protected readonly skeletonItems = [1, 2, 3];
  protected readonly minDate: string;
  protected readonly maxDate: string;

  protected readonly form = signal<SearchForm>({ date: '', start: '', end: '', people: '' });
  protected readonly fieldErrors = signal<FieldErrors>({});
  /** The last submit failed validation: result area hidden, fields re-validated on change/blur. */
  private readonly invalid = signal(false);

  /** Last submitted (valid) search — Refresh / Try again / background refresh re-run it. */
  private readonly lastQuery = signal<SearchQuery | null>(null);
  protected readonly results = signal<SearchResults | null>(null);
  protected readonly resultsQuery = signal<SearchQuery | null>(null);
  protected readonly checkedAt = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly showSkeleton = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly retryable = signal(true);
  protected readonly errorAnnounceSeq = signal<number | null>(null);
  protected readonly notice = signal<SuccessNotice | null>(null);
  protected readonly dialog = signal<{ readonly room: Room; readonly query: SearchQuery } | null>(null);

  private announceCounter = 0;
  private catalog: Room[] | null = null;
  private readonly runs$ = new Subject<SearchRun | null>();
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;
  private cooldownTimer: ReturnType<typeof setTimeout> | undefined;

  protected readonly errorList = computed(() => {
    const errors = this.fieldErrors();
    return (['date', 'start', 'end', 'people'] as const)
      .filter((field) => errors[field] !== undefined)
      .map((field) => ({ field, id: FIELD_IDS[field], message: errors[field] as string }));
  });

  protected readonly startOptions = computed(() => withCurrent(START_OPTIONS, this.form().start));
  protected readonly endOptions = computed(() => withCurrent(END_OPTIONS, this.form().end));
  protected readonly showResultsArea = computed(() => !this.invalid() && this.lastQuery() !== null);

  protected readonly summary = computed(() => {
    const r = this.results();
    const q = this.resultsQuery();
    return r && q ? summaryText(r.available.length, q) : '';
  });
  protected readonly range = computed(() => {
    const q = this.resultsQuery();
    return q ? formatMinutesRange(q.startMinutes, q.endMinutes) : '';
  });
  protected readonly empty = computed(() => {
    const r = this.results();
    const q = this.resultsQuery();
    return r && q ? emptyCopy(r, q) : { title: '', hint: null };
  });
  protected readonly tooSmall = computed(() => {
    const r = this.results();
    const q = this.resultsQuery();
    return r?.tooSmall && q ? tooSmallText(r.tooSmall, q.people) : '';
  });
  /** Router state for "View schedule" so "Back to results" restores the search (§2). */
  protected readonly scheduleState = computed(() => {
    const q = this.resultsQuery();
    return q ? { search: queryParamsOf(q) } : {};
  });

  constructor() {
    const now = new Date();
    const today = localDateOf(now);
    this.minDate = today;
    this.maxDate = addDays(today, HORIZON_DAYS);

    this.destroyRef.onDestroy(() => {
      clearTimeout(this.skeletonTimer);
      clearTimeout(this.cooldownTimer);
    });

    this.runs$
      .pipe(
        switchMap((run) => (run === null ? EMPTY : this.fetch(run.query).pipe(map((outcome) => ({ run, outcome }))))),
        takeUntilDestroyed(),
      )
      .subscribe(({ run, outcome }) => this.apply(run, outcome));

    const params = this.route.snapshot.queryParamMap;
    const { form, fromUrl } = formFromParams(
      {
        date: params.get('date'),
        start: params.get('start'),
        end: params.get('end'),
        people: params.get('people'),
      },
      now,
    );
    this.form.set(form);
    const { errors, query } = validateSearch(form, now);
    if (query) {
      this.runSearch(query, 'initial');
    } else if (fromUrl) {
      // Parsed URL values that violate a rule: shown with their errors, no results, focus stays on h1.
      this.fieldErrors.set(errors);
      this.invalid.set(true);
    }
  }

  protected equipment(room: Room): string {
    return equipmentText(room);
  }

  protected setField(field: SearchField, value: string): void {
    this.form.update((f) => ({ ...f, [field]: value }));
  }

  protected setStart(value: string): void {
    this.form.update((f) => ({ ...f, start: value, end: shiftEnd(f.start, f.end, value) }));
    this.fieldChanged('start');
  }

  /** After a failed submit: re-validate on change/blur (errors disappear when fixed). */
  protected fieldChanged(field: SearchField): void {
    if (!this.invalid()) return;
    this.fieldErrors.set(revalidate(this.fieldErrors(), field, this.form(), new Date()));
  }

  protected focusField(event: Event, id: string): void {
    event.preventDefault();
    this.host.nativeElement.querySelector<HTMLElement>(`#${id}`)?.focus();
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    if (this.pending()) return; // repeated clicks while pending are ignored
    const { errors, query } = validateSearch(this.form(), new Date());
    if (!query) {
      this.runs$.next(null); // drop any in-flight background refresh
      this.invalid.set(true);
      this.fieldErrors.set(errors);
      this.results.set(null);
      this.notice.set(null);
      this.error.set(null);
      afterNextRender(() => this.summaryBox()?.nativeElement.focus(), { injector: this.injector });
      return;
    }
    this.invalid.set(false);
    this.fieldErrors.set({});
    void this.router.navigate([], { relativeTo: this.route, queryParams: queryParamsOf(query), replaceUrl: true });
    this.runSearch(query, 'user');
  }

  protected refresh(): void {
    const query = this.lastQuery();
    if (query && !this.pending()) this.runSearch(query, 'user');
  }

  protected retry(): void {
    const query = this.lastQuery();
    if (query && !this.pending()) this.runSearch(query, 'retry');
  }

  /** Re-runs the last submitted search without moving focus or announcing (§7). */
  protected backgroundRefresh(): void {
    const query = this.lastQuery();
    if (query && !this.pending()) this.runs$.next({ query, mode: 'background' });
  }

  protected openBooking(room: Room): void {
    const query = this.resultsQuery();
    if (query) this.dialog.set({ room, query });
  }

  protected onBooked(booking: Booking): void {
    const d = this.dialog();
    this.dialog.set(null);
    if (!d) return;
    this.notice.set({ roomName: d.room.name, summary: bookedSummary(d.query, booking.title) });
    afterNextRender(() => this.noticeHeading()?.nativeElement.focus(), { injector: this.injector });
    this.backgroundRefresh();
  }

  protected onDialogClosed(target: BookingDialogClose): void {
    const d = this.dialog();
    if (!d) return; // duplicate close request (UX-F2-02): focus was already returned
    this.dialog.set(null);
    afterNextRender(
      () => {
        const trigger =
          target === 'trigger'
            ? Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-book-room]')).find(
                (b) => b.dataset['bookRoom'] === d.room.roomId,
              )
            : undefined;
        (trigger ?? this.resultsHeading()?.nativeElement)?.focus();
      },
      { injector: this.injector },
    );
  }

  protected dismissNotice(): void {
    this.notice.set(null);
    afterNextRender(() => this.resultsHeading()?.nativeElement.focus(), { injector: this.injector });
  }

  private runSearch(query: SearchQuery, mode: Exclude<SearchMode, 'background'>): void {
    this.lastQuery.set(query);
    this.pending.set(true);
    if (mode !== 'retry') {
      // Never offer Book on outdated results (§4.6 Loading).
      this.results.set(null);
      this.error.set(null);
    }
    if (mode === 'user') this.notice.set(null);
    this.showSkeleton.set(false);
    clearTimeout(this.skeletonTimer);
    this.skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);
    this.runs$.next({ query, mode });
  }

  private fetch(query: SearchQuery): Observable<Outcome> {
    const catalog$: Observable<Room[] | null> = this.catalog
      ? of(this.catalog)
      : this.api.getRooms().pipe(catchError(() => of(null)));
    return forkJoin({
      available: this.api.getAvailability(query.startUtc, query.endUtc, query.people),
      catalog: catalog$,
    }).pipe(
      map(({ available, catalog }): Outcome => ({ ok: true, available, catalog })),
      catchError((err: unknown) => of<Outcome>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(run: SearchRun, outcome: Outcome): void {
    if (outcome.ok && outcome.catalog) this.catalog = outcome.catalog;
    if (run.mode === 'background') {
      if (outcome.ok) this.showResults(run.query, outcome.available);
      return; // background failures keep the current list (not announced)
    }

    clearTimeout(this.skeletonTimer);
    this.pending.set(false);
    this.showSkeleton.set(false);
    const userInitiated = run.mode !== 'initial';

    if (outcome.ok) {
      this.error.set(null);
      this.errorAnnounceSeq.set(null);
      this.showResults(run.query, outcome.available);
      if (userInitiated) this.announcer.announce(announcementText(outcome.available.length, run.query));
      if (run.mode === 'retry') {
        afterNextRender(() => this.resultsHeading()?.nativeElement.focus(), { injector: this.injector });
      }
      return;
    }

    const err = outcome.error;
    if (err.kind === 'unauthorized') return; // interceptor ends the session
    this.results.set(null);
    if (err.kind === 'rate-limited') {
      this.error.set('Too many requests. Try again in a moment.');
      this.retryable.set(false);
      clearTimeout(this.cooldownTimer);
      this.cooldownTimer = setTimeout(() => this.retryable.set(true), RATE_LIMIT_COOLDOWN_MS);
    } else {
      // Server rule violations (booking.*) are shown verbatim (contract §3); anything else is generic.
      const ruleDetail = err.kind === 'client' && err.code?.startsWith('booking.') ? err.detail : null;
      this.error.set(ruleDetail ?? "Rooms couldn't be loaded.");
      this.retryable.set(true);
    }
    this.errorAnnounceSeq.set(userInitiated ? ++this.announceCounter : null);
  }

  private showResults(query: SearchQuery, available: Room[]): void {
    this.results.set(partitionResults(available, this.catalog, query.people));
    this.resultsQuery.set(query);
    this.checkedAt.set(formatOrgClock(new Date()));
  }
}

/** Keeps a URL-provided value that is not in the option list visible (so its validation error makes sense). */
function withCurrent(options: readonly string[], current: string): readonly string[] {
  return current === '' || options.includes(current) ? options : [current, ...options];
}
