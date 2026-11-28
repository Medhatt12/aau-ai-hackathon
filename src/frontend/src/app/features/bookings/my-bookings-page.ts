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
import { RouterLink } from '@angular/router';
import { catchError, forkJoin, interval, map, Observable, of, Subject, switchMap } from 'rxjs';
import { Booking, Room } from '../../contracts/rest-spacepulse-api-v1';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { ApiError, asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { formatOrgClock, formatOrgDate, formatOrgRange } from '../../shared/time/org-time';
import { BTN_PRIMARY, LINK } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { PageAlert } from '../../shared/ui/page-alert';
import { BookingCard, BookingCardView } from './booking-card';
import { CancelBookingDialog } from './cancel-booking-dialog';
import {
  canCancel,
  displayStatus,
  hasStartedUncancellable,
  myBookingsWindow,
  splitSections,
  statusView,
  UNCONFIRMED_FLAG,
} from './my-bookings';

/** Time-dependent rules (cancel offered, section membership) are re-evaluated every 30 s (§4). */
export const TICK_MS = 30_000;
const SKELETON_DELAY_MS = 300;

type LoadMode = 'initial' | 'retry' | 'background';

type Outcome =
  | { readonly ok: true; readonly bookings: Booking[]; readonly catalog: Room[] | null }
  | { readonly ok: false; readonly error: ApiError };

type CardView = BookingCardView;

/**
 * My bookings (`/bookings`) — my-bookings-check-in-release.md v2 §1–§9, US-006 AC1–AC4.
 * No check-in, release, countdown or EcoPoints UI in ITER-01 (§10 is a later iteration).
 */
@Component({
  selector: 'app-my-bookings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, RouterLink, CancelBookingDialog, BookingCard],
  host: { class: 'block sp-route-fade' },
  template: `
    <div class="max-w-3xl">
      <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">My bookings</h1>

      <div class="mt-6" [attr.aria-busy]="(loading() && !bookings()) || null">
        @if (error(); as message) {
          <app-page-alert
            class="mb-4 block"
            [message]="message"
            actionLabel="Try again"
            [announceSeq]="errorAnnounceSeq()"
            [busy]="loading()"
            (action)="load('retry')"
          />
        }

        @if (loading() && !bookings()) {
          <span class="sr-only">Loading your bookings…</span>
          @if (showSkeleton()) {
            <div class="space-y-4" aria-hidden="true">
              @for (i of skeletonItems; track i) {
                <div class="rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                  <div class="sp-skeleton h-6 w-1/3"></div>
                  <div class="sp-skeleton mt-3 h-4 w-2/3"></div>
                  <div class="sp-skeleton mt-2 h-4 w-1/4"></div>
                </div>
              }
            </div>
          }
        }

        @if (bookings(); as all) {
          @if (all.length === 0) {
            <div class="flex gap-3 rounded-lg bg-surface p-6 shadow-sm" data-testid="empty-all">
              <app-icon name="calendar" [size]="24" class="text-text-muted" />
              <div>
                <p class="text-text">You have no bookings yet.</p>
                <a routerLink="/rooms" [class]="primary + ' mt-3 min-h-11'">Find a room</a>
              </div>
            </div>
          } @else {
            <section aria-labelledby="upcoming-heading">
              <h2 #upcomingHeading id="upcoming-heading" tabindex="-1" class="text-xl font-semibold">
                Upcoming ({{ upcoming().length }})
              </h2>
              @if (upcoming().length === 0) {
                <p class="mt-2 text-text" data-testid="empty-upcoming">
                  No upcoming bookings.
                  <a routerLink="/rooms" [class]="link + ' inline-flex min-h-11 items-center'">Find a room</a>
                </p>
              } @else {
                <ul class="mt-3 space-y-4" data-testid="upcoming-list">
                  @for (card of upcoming(); track card.booking.bookingId) {
                    <li>
                      <app-booking-card [card]="card" (cancel)="openCancel(card)" />
                    </li>
                  }
                </ul>
              }
            </section>

            <section aria-labelledby="past-heading" class="mt-8">
              <h2 id="past-heading" class="text-xl font-semibold">Past 7 days ({{ past().length }})</h2>
              @if (past().length === 0) {
                <p class="mt-2 text-text" data-testid="empty-past">No bookings in the last 7 days.</p>
              } @else {
                <ul class="mt-3 space-y-4" data-testid="past-list">
                  @for (card of past(); track card.booking.bookingId) {
                    <li>
                      <app-booking-card [card]="card" (cancel)="openCancel(card)" />
                    </li>
                  }
                </ul>
              }
            </section>
          }
        }
      </div>
    </div>


    @if (cancelTarget(); as c) {
      <app-cancel-booking-dialog
        variant="own"
        heading="Cancel booking?"
        [bookingId]="c.booking.bookingId"
        [summary]="c.roomName + ' · ' + c.date + ', ' + c.range"
        (cancelled)="onCancelled($event)"
        (closed)="onCancelClosed()"
        (reload)="load('background')"
      />
    }
  `,
})
export class MyBookingsPage {
  private readonly api = inject(SpacePulseApi);
  private readonly announcer = inject(Announcer);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly upcomingHeading = viewChild<ElementRef<HTMLElement>>('upcomingHeading');

  protected readonly link = LINK;
  protected readonly primary = BTN_PRIMARY;
  protected readonly skeletonItems = [1, 2];

  protected readonly bookings = signal<readonly Booking[] | null>(null);
  private readonly roomNames = signal<ReadonlyMap<string, string>>(new Map());
  protected readonly loading = signal(false);
  protected readonly showSkeleton = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorAnnounceSeq = signal<number | null>(null);
  protected readonly cancelTarget = signal<CardView | null>(null);
  private readonly now = signal(new Date());
  private lastLoadedAt: Date | null = null;
  private announceCounter = 0;
  private readonly loads$ = new Subject<LoadMode>();
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;

  private readonly sections = computed(() => {
    const list = this.bookings() ?? [];
    const now = this.now();
    const names = this.roomNames();
    const { upcoming, past } = splitSections(list, now);
    const toCard = (booking: Booking): CardView => ({
      booking,
      roomName: names.get(booking.roomId) ?? booking.roomId,
      date: formatOrgDate(booking.startUtc),
      range: formatOrgRange(booking.startUtc, booking.endUtc),
      people: booking.attendees === 1 ? '1 person' : `${booking.attendees} people`,
      status: statusView(displayStatus(booking, now)),
      unconfirmed: booking.flags.includes(UNCONFIRMED_FLAG),
      cancellable: canCancel(booking, now),
      started: hasStartedUncancellable(booking, now),
    });
    return { upcoming: upcoming.map(toCard), past: past.map(toCard) };
  });
  protected readonly upcoming = computed(() => this.sections().upcoming);
  protected readonly past = computed(() => this.sections().past);

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.skeletonTimer));
    interval(TICK_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.now.set(new Date()));
    this.loads$
      .pipe(
        switchMap((mode) => this.fetch().pipe(map((outcome) => ({ mode, outcome })))),
        takeUntilDestroyed(),
      )
      .subscribe(({ mode, outcome }) => this.apply(mode, outcome));
    this.load('initial');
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
    this.loads$.next(mode);
  }

  protected openCancel(card: CardView): void {
    if (canCancel(card.booking, new Date())) this.cancelTarget.set(card);
  }

  protected onCancelled(updated: Booking): void {
    const card = this.cancelTarget();
    this.cancelTarget.set(null);
    this.bookings.update((list) => (list ?? []).map((b) => (b.bookingId === updated.bookingId ? updated : b)));
    if (card) this.announcer.announce(`Booking for ${card.roomName} on ${card.date} cancelled.`);
    afterNextRender(() => this.focusStatus(updated.bookingId) || this.upcomingHeading()?.nativeElement.focus(), {
      injector: this.injector,
    });
  }

  protected onCancelClosed(): void {
    const card = this.cancelTarget();
    if (!card) return; // duplicate close request (UX-F2-02): focus was already returned
    this.cancelTarget.set(null);
    afterNextRender(
      () => {
        const id = card.booking.bookingId;
        const button = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-cancel-booking]')).find(
          (b) => b.dataset['cancelBooking'] === id,
        );
        if (button) button.focus();
        else if (!this.focusStatus(id)) this.upcomingHeading()?.nativeElement.focus();
      },
      { injector: this.injector },
    );
  }

  private focusStatus(bookingId: string): boolean {
    const status = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-booking-status]')).find(
      (s) => s.dataset['bookingStatus'] === bookingId,
    );
    status?.focus();
    return status !== undefined;
  }

  private fetch(): Observable<Outcome> {
    const { fromUtc, toUtc } = myBookingsWindow(new Date());
    const catalog$: Observable<Room[] | null> =
      this.roomNames().size > 0 ? of(null) : this.api.getRooms().pipe(catchError(() => of(null)));
    return forkJoin({ bookings: this.api.getMyBookings(fromUtc, toUtc), catalog: catalog$ }).pipe(
      map(({ bookings, catalog }): Outcome => ({ ok: true, bookings, catalog })),
      catchError((err: unknown) => of<Outcome>({ ok: false, error: asApiError(err) })),
    );
  }

  private apply(mode: LoadMode, outcome: Outcome): void {
    if (mode !== 'background') {
      clearTimeout(this.skeletonTimer);
      this.loading.set(false);
      this.showSkeleton.set(false);
    }
    if (outcome.ok) {
      if (outcome.catalog) this.roomNames.set(new Map(outcome.catalog.map((r) => [r.roomId, r.name])));
      this.now.set(new Date());
      this.lastLoadedAt = new Date();
      this.bookings.set(outcome.bookings);
      this.error.set(null);
      this.errorAnnounceSeq.set(null);
      return;
    }
    if (outcome.error.kind === 'unauthorized') return;
    const base =
      outcome.error.kind === 'rate-limited'
        ? 'Too many requests. Try again in a moment.'
        : "Your bookings couldn't be loaded.";
    this.error.set(
      this.bookings() !== null && this.lastLoadedAt
        ? `${base} Showing bookings as of ${formatOrgClock(this.lastLoadedAt)}.`
        : base,
    );
    this.errorAnnounceSeq.set(mode === 'retry' ? ++this.announceCounter : null);
  }
}
