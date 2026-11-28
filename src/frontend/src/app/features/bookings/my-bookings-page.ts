import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injector,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { catchError, defer, forkJoin, interval, map, Observable, of, Subject, switchMap } from 'rxjs';
import { Booking, Room } from '../../contracts/rest-spacepulse-api-v1';
import { MyBookingChangedMessage } from '../../contracts/signalr-room-status-v1';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { ApiError, asApiError } from '../../core/http/api-error';
import { LiveHub } from '../../core/realtime/live-hub';
import { graceLabel, TimersService } from '../../core/settings/timers.service';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { formatOrgClock, formatOrgDate, formatOrgRange } from '../../shared/time/org-time';
import { BTN_PRIMARY, LINK } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { LiveConnectionBanner } from '../../shared/ui/live-connection-banner';
import { PageAlert } from '../../shared/ui/page-alert';
import { BookingCard, BookingCardView } from './booking-card';
import { CancelBookingDialog } from './cancel-booking-dialog';
import { checkInErrorView } from './check-in-errors';
import {
  canCancel,
  cardLines,
  cardState,
  cardStatusView,
  isUnconfirmed,
  myBookingsWindow,
  splitSections,
  stateBoundaries,
} from './my-bookings';

/** Time-dependent rules (cancel offered, section membership) are re-evaluated every 30 s (§4). */
export const TICK_MS = 30_000;
/** Safety re-fetch for a card in state D without a push: at grace expiry + 65 s (§10.5, BR-013 ≤ 60 s). */
export const SAFETY_REFETCH_MS = 65_000;
/** Push announcements are coalesced to at most one per 10 s (§10.5, A11Y-D2). */
export const PUSH_ANNOUNCE_INTERVAL_MS = 10_000;
/** "Live updates restored." notice auto-hides (§10.6). */
export const NOTICE_RESTORED_HIDE_MS = 5_000;
const SKELETON_DELAY_MS = 300;

type LoadMode = 'initial' | 'retry' | 'background';
type Notice = 'none' | 'paused' | 'restored';

type Outcome =
  | { readonly ok: true; readonly bookings: Booking[]; readonly catalog: Room[] | null }
  | { readonly ok: false; readonly error: ApiError };

type CardView = BookingCardView;

/**
 * My bookings (`/bookings`) — my-bookings-check-in-release.md v3 §1–§10: US-006 AC1–AC4 (ITER-01) and, ITER-02,
 * card states A–I, CheckInWindowLine with the S1 grace label (US-011-AC7), manual check-in (US-012), live updates
 * via `MyBookingChanged`, safety re-fetch and the paused / restored notice. No early-release UI (US-013 stretch).
 */
@Component({
  selector: 'app-my-bookings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, RouterLink, CancelBookingDialog, BookingCard, LiveConnectionBanner],
  host: { class: 'block sp-route-fade', '(focusin)': 'onFocusIn($event)', '(focusout)': 'onFocusOut($event)' },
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

        @switch (notice()) {
          @case ('paused') {
            <app-live-connection-banner
              class="mb-4"
              variant="warning"
              message="Live updates paused. Booking statuses may be out of date."
            />
          }
          @case ('restored') {
            <app-live-connection-banner class="mb-4" variant="success" message="Live updates restored." />
          }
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
                      <app-booking-card [card]="card" (cancel)="openCancel(card)" (checkIn)="checkIn(card)" />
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
                      <app-booking-card [card]="card" (cancel)="openCancel(card)" (checkIn)="checkIn(card)" />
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
  private readonly hub = inject(LiveHub);
  private readonly timers = inject(TimersService);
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
  protected readonly notice = signal<Notice>('none');
  private readonly checkingIn = signal<ReadonlySet<string>>(new Set());
  private readonly cooldown = signal<ReadonlySet<string>>(new Set());
  private readonly cardErrors = signal<ReadonlyMap<string, string>>(new Map());
  private readonly now = signal(new Date());
  private lastLoadedAt: Date | null = null;
  private announceCounter = 0;
  private readonly loads$ = new Subject<LoadMode>();
  /** A B2 request is in flight (any mode). */
  private loadInFlight = false;
  /**
   * Pushes received while a B2 request is in flight, newest per booking. The response may predate them, so they
   * are re-applied on top of it (review F03) — a push stays authoritative over an older load.
   */
  private readonly pushedDuringLoad = new Map<string, Booking>();
  /** A background reload was requested while a user load was in flight; it runs once that load completes. */
  private backgroundQueued = false;
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;
  private noticeTimer: ReturnType<typeof setTimeout> | undefined;

  /** Bookings cancelled by this user on this page — their `Cancelled` push echo is not announced. */
  private readonly ownActions = new Set<string>();
  /** Bookings for which a push arrived (no safety re-fetch needed). */
  private readonly pushedIds = new Set<string>();
  private readonly safetyScheduled = new Set<string>();
  private readonly safetyTimers = new Map<string, ReturnType<typeof setTimeout>>();
  /** Bookings whose safety re-fetch result is announced like the push equivalent. */
  private readonly safetyIds = new Set<string>();
  private readonly cooldownTimers = new Set<ReturnType<typeof setTimeout>>();
  private pendingAnnouncements: string[] = [];
  private lastAnnounceAt = Number.NEGATIVE_INFINITY;
  private announceTimer: ReturnType<typeof setTimeout> | undefined;
  /** Card that contained keyboard focus (focus is moved to its status line if the focused control vanishes). */
  private focusedCard: string | null = null;

  private readonly sections = computed(() => {
    const list = this.bookings() ?? [];
    const now = this.now();
    const names = this.roomNames();
    const timers = this.timers.timers();
    const grace = timers ? graceLabel(timers) : null;
    const pending = this.checkingIn();
    const cooling = this.cooldown();
    const errors = this.cardErrors();
    const { upcoming, past } = splitSections(list, now);
    const toCard = (booking: Booking): CardView => {
      const roomName = names.get(booking.roomId) ?? booking.roomId;
      const state = cardState(booking, now);
      const id = booking.bookingId;
      return {
        booking,
        roomName,
        date: formatOrgDate(booking.startUtc),
        range: formatOrgRange(booking.startUtc, booking.endUtc),
        people: booking.attendees === 1 ? '1 person' : `${booking.attendees} people`,
        state,
        status: cardStatusView(booking, now),
        lines: cardLines(booking, now, roomName, grace),
        cancellable: (state === 'A' || state === 'B') && canCancel(booking, now),
        checkInOffered: state === 'B' || state === 'C',
        checkingIn: pending.has(id),
        checkInCooldown: cooling.has(id),
        error: errors.get(id) ?? null,
      };
    };
    return { upcoming: upcoming.map(toCard), past: past.map(toCard) };
  });
  protected readonly upcoming = computed(() => this.sections().upcoming);
  protected readonly past = computed(() => this.sections().past);

  constructor() {
    this.timers.ensureLoaded();
    this.destroyRef.onDestroy(() => {
      clearTimeout(this.skeletonTimer);
      clearTimeout(this.noticeTimer);
      clearTimeout(this.announceTimer);
      for (const timer of this.safetyTimers.values()) clearTimeout(timer);
      for (const timer of this.cooldownTimers) clearTimeout(timer);
    });
    interval(TICK_MS)
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.now.set(new Date()));
    this.loads$
      .pipe(
        switchMap((mode) =>
          defer(() => {
            // A new request (incl. one replacing a cancelled one) sees every push received so far.
            this.loadInFlight = true;
            this.pushedDuringLoad.clear();
            return this.fetch();
          }).pipe(map((outcome) => ({ mode, outcome }))),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(({ mode, outcome }) => this.apply(mode, outcome));
    this.hub.myBooking$.pipe(takeUntilDestroyed()).subscribe((message) => this.onPush(message));
    // After any hub (re)connect re-fetch B2 — pushes may have been missed (§10.5, contract C1).
    this.hub.connected$.pipe(takeUntilDestroyed()).subscribe(() => this.load('background'));

    effect(() => {
      if (this.hub.paused()) untracked(() => this.enterPaused());
    });

    // Exact re-evaluation at the next O / G / S / E boundary within the 30 s tick (§10.5 "Timers").
    effect((onCleanup) => {
      const list = this.bookings() ?? [];
      const now = this.now().getTime();
      let next = Number.POSITIVE_INFINITY;
      for (const booking of list) {
        for (const t of stateBoundaries(booking)) if (t > now && t < next) next = t;
      }
      if (next - now > TICK_MS) return;
      const timer = setTimeout(() => this.now.set(new Date()), next - now);
      onCleanup(() => clearTimeout(timer));
    });

    // Safety re-fetch: a card entering state D gets one B2 re-fetch at G + 65 s unless a push arrives first.
    effect(() => {
      const cards = [...this.upcoming(), ...this.past()];
      untracked(() => this.scheduleSafety(cards));
    });

    // Pushes / re-fetches never move focus — except when the focused control disappeared (§10.5).
    effect(() => {
      this.sections();
      afterNextRender(() => this.restoreFocusIfLost(), { injector: this.injector });
    });

    this.load('initial');
  }

  protected load(mode: LoadMode): void {
    // A background reload must never cancel (switchMap) a user load and leave the skeleton stuck (CR-F2-05).
    // It is not dropped either: the user load may have started before the reason for the reload (e.g. the safety
    // re-fetch at G + 65 s), so it runs once after that load (review F03).
    if (mode === 'background' && this.loading()) {
      this.backgroundQueued = true;
      return;
    }
    if (mode !== 'background') {
      this.loading.set(true);
      this.showSkeleton.set(false);
      clearTimeout(this.skeletonTimer);
      this.skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);
    }
    this.loads$.next(mode);
  }

  protected openCancel(card: CardView): void {
    this.cardErrors.set(new Map());
    if (canCancel(card.booking, new Date()) && !this.checkingIn().has(card.booking.bookingId)) {
      this.cancelTarget.set(card);
    }
  }

  protected onCancelled(updated: Booking): void {
    const card = this.cancelTarget();
    this.cancelTarget.set(null);
    this.ownActions.add(updated.bookingId);
    this.replace(updated);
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

  /** B5 (§10.4): not optimistic, no dialog; success → status line focused + announcement. */
  protected checkIn(card: CardView): void {
    const id = card.booking.bookingId;
    if (this.checkingIn().has(id) || this.cooldown().has(id)) return;
    this.cardErrors.set(new Map()); // a CardError stays until the next user action
    this.checkingIn.update((set) => new Set(set).add(id));
    this.api
      .checkIn(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.setPending(id, false);
          this.replace(updated);
          this.announcer.announce(`Checked in to ${card.roomName}.`);
          afterNextRender(() => this.focusStatus(id), { injector: this.injector });
        },
        error: (err: unknown) => {
          this.setPending(id, false);
          const view = checkInErrorView(asApiError(err), card.booking);
          if (!view) return;
          this.cardErrors.update((errors) => new Map(errors).set(id, view.message));
          if (view.reevaluate) this.now.set(new Date());
          if (view.cooldownMs > 0) this.startCooldown(id, view.cooldownMs);
          if (view.refetch) this.load('background');
        },
      });
  }

  protected onFocusIn(event: FocusEvent): void {
    this.focusedCard = cardIdOf(event.target);
  }

  protected onFocusOut(event: FocusEvent): void {
    if (event.relatedTarget instanceof Node) return; // the matching focusin updates the state
    const target = event.target;
    // Focus went nowhere: keep tracking only if the focused element was removed (handled by restoreFocusIfLost).
    queueMicrotask(() => {
      if (target instanceof Node && target.isConnected) this.focusedCard = null;
    });
  }

  private setPending(id: string, pending: boolean): void {
    this.checkingIn.update((set) => {
      const next = new Set(set);
      if (pending) next.add(id);
      else next.delete(id);
      return next;
    });
  }

  private startCooldown(id: string, ms: number): void {
    this.cooldown.update((set) => new Set(set).add(id));
    const timer = setTimeout(() => {
      this.cooldownTimers.delete(timer);
      this.cooldown.update((set) => {
        const next = new Set(set);
        next.delete(id);
        return next;
      });
    }, ms);
    this.cooldownTimers.add(timer);
  }

  private replace(updated: Booking): void {
    this.bookings.update((list) => (list ?? []).map((b) => (b.bookingId === updated.bookingId ? updated : b)));
    this.now.set(new Date());
  }

  // ---- live updates (§10.5) ----------------------------------------------------------------------------------

  private onPush(message: MyBookingChangedMessage): void {
    const booking = message.booking;
    const id = booking.bookingId;
    this.pushedIds.add(id);
    clearTimeout(this.safetyTimers.get(id));
    this.safetyTimers.delete(id);
    if (this.loadInFlight) this.pushedDuringLoad.set(id, booking);
    const list = this.bookings();
    if (list === null) return; // the pending initial load applies the push on top of its response
    const exists = list.some((b) => b.bookingId === id);
    if (!exists && !insideMyBookingsWindow(booking)) return;
    this.bookings.set(exists ? list.map((b) => (b.bookingId === id ? booking : b)) : [...list, booking]);
    this.now.set(new Date());
    const text = this.announcementFor(message.reason, booking);
    if (text) this.queueAnnouncement(text);
  }

  private announcementFor(reason: string, booking: Booking): string | null {
    const room = this.roomNames().get(booking.roomId) ?? booking.roomId;
    switch (reason) {
      case 'AutoReleased':
        return `Your booking for ${room} was released — no one checked in.`;
      case 'CheckedIn':
        return booking.checkIn?.method === 'Presence'
          ? `Checked in to ${room} — presence detected by the room sensor.`
          : null;
      case 'Unconfirmed':
        return `${room} wasn't released — the sensor couldn't confirm whether the room is in use.`;
      case 'Cancelled':
        return this.ownActions.has(booking.bookingId)
          ? null
          : `Your booking for ${room} on ${formatOrgDate(booking.startUtc)} was cancelled.`;
      default:
        return null; // Created, Completed, unknown reasons
    }
  }

  private queueAnnouncement(text: string): void {
    this.pendingAnnouncements.push(text);
    if (this.announceTimer !== undefined) return;
    const wait = this.lastAnnounceAt + PUSH_ANNOUNCE_INTERVAL_MS - Date.now();
    if (wait <= 0) this.flushAnnouncements();
    else this.announceTimer = setTimeout(() => this.flushAnnouncements(), wait);
  }

  private flushAnnouncements(): void {
    this.announceTimer = undefined;
    const pending = this.pendingAnnouncements;
    this.pendingAnnouncements = [];
    if (pending.length === 0) return;
    this.announcer.announce(pending.length === 1 ? pending[0] : `${pending.length} updates on your bookings.`);
    this.lastAnnounceAt = Date.now();
  }

  private scheduleSafety(cards: readonly CardView[]): void {
    const now = Date.now();
    for (const card of cards) {
      if (card.state !== 'D') continue;
      const id = card.booking.bookingId;
      if (this.safetyScheduled.has(id)) continue;
      this.safetyScheduled.add(id); // one per booking
      const at = Date.parse(card.booking.checkInWindow.graceExpiresAtUtc) + SAFETY_REFETCH_MS;
      if (Number.isNaN(at) || at <= now || this.pushedIds.has(id)) continue; // freshly loaded data is current
      this.safetyTimers.set(
        id,
        setTimeout(() => {
          this.safetyTimers.delete(id);
          if (this.pushedIds.has(id)) return;
          this.safetyIds.add(id);
          this.load('background');
        }, at - now),
      );
    }
  }

  /** Safety re-fetch results are announced like the push equivalent (§10.5). */
  private announceSafetyResults(previous: readonly Booking[], next: readonly Booking[]): void {
    if (this.safetyIds.size === 0) return;
    for (const id of this.safetyIds) {
      const before = previous.find((b) => b.bookingId === id);
      const after = next.find((b) => b.bookingId === id);
      if (!before || !after) continue;
      let reason: string | null = null;
      if (after.status === 'AutoReleased' && before.status !== 'AutoReleased') reason = 'AutoReleased';
      else if (isUnconfirmed(after) && !isUnconfirmed(before)) reason = 'Unconfirmed';
      else if (after.status === 'CheckedIn' && before.status !== 'CheckedIn') reason = 'CheckedIn';
      const text = reason ? this.announcementFor(reason, after) : null;
      if (text) this.queueAnnouncement(text);
    }
    this.safetyIds.clear();
  }

  private enterPaused(): void {
    if (this.notice() === 'paused') return;
    clearTimeout(this.noticeTimer);
    this.notice.set('paused');
    this.announcer.announce('Live updates paused.');
  }

  private restoreNotice(): void {
    this.notice.set('restored');
    this.announcer.announce('Live updates restored.');
    clearTimeout(this.noticeTimer);
    this.noticeTimer = setTimeout(() => {
      if (this.notice() === 'restored') this.notice.set('none');
    }, NOTICE_RESTORED_HIDE_MS);
  }

  // ---- focus helpers ------------------------------------------------------------------------------------------

  private focusStatus(bookingId: string): boolean {
    const status = Array.from(this.host.nativeElement.querySelectorAll<HTMLElement>('[data-booking-status]')).find(
      (s) => s.dataset['bookingStatus'] === bookingId,
    );
    status?.focus();
    return status !== undefined;
  }

  private restoreFocusIfLost(): void {
    const id = this.focusedCard;
    if (!id) return;
    const active = document.activeElement;
    if (active && active !== document.body && active !== document.documentElement) return;
    if (!this.focusStatus(id)) this.focusedCard = null;
  }

  // ---- loading ------------------------------------------------------------------------------------------------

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
    this.loadInFlight = false;
    const pushed = [...this.pushedDuringLoad.values()];
    this.pushedDuringLoad.clear();
    // A background reload queued during this user load runs now; safety results are announced from its response.
    const followUp = mode !== 'background' && this.backgroundQueued;
    this.backgroundQueued = false;
    if (mode !== 'background') {
      clearTimeout(this.skeletonTimer);
      this.loading.set(false);
      this.showSkeleton.set(false);
    }
    if (outcome.ok) {
      if (outcome.catalog) this.roomNames.set(new Map(outcome.catalog.map((r) => [r.roomId, r.name])));
      const previous = this.bookings() ?? [];
      const next = withPushes(outcome.bookings, pushed);
      this.now.set(new Date());
      this.lastLoadedAt = new Date();
      this.bookings.set(next);
      this.error.set(null);
      this.errorAnnounceSeq.set(null);
      if (!followUp) this.announceSafetyResults(previous, next);
      if (this.notice() === 'paused' && this.hub.state() === 'connected') this.restoreNotice();
      if (followUp) this.load('background');
      return;
    }
    if (followUp && outcome.error.kind !== 'unauthorized') {
      this.load('background');
    } else {
      this.safetyIds.clear();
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

function cardIdOf(target: EventTarget | null): string | null {
  if (!(target instanceof Element)) return null;
  return target.closest<HTMLElement>('[data-booking-card]')?.dataset['bookingCard'] ?? null;
}

/** The booking overlaps the current B2 window (Past 7 days … +14 days). */
function insideMyBookingsWindow(booking: Booking): boolean {
  const { fromUtc, toUtc } = myBookingsWindow(new Date());
  return Date.parse(booking.startUtc) < Date.parse(toUtc) && Date.parse(booking.endUtc) > Date.parse(fromUtc);
}

/** Re-applies pushes received during a B2 request on top of its (possibly older) response (review F03). */
function withPushes(loaded: readonly Booking[], pushed: readonly Booking[]): Booking[] {
  const result = [...loaded];
  for (const booking of pushed) {
    const index = result.findIndex((b) => b.bookingId === booking.bookingId);
    if (index >= 0) result[index] = booking;
    else if (insideMyBookingsWindow(booking)) result.push(booking);
  }
  return result;
}
