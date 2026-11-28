import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  afterNextRender,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Booking, CreateBookingRequest, Room } from '../../contracts/rest-spacepulse-api-v1';
import { asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { BTN_PRIMARY, BTN_SECONDARY, DIALOG_BTN_SIZE, INPUT } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { ModalDialog } from '../../shared/ui/modal-dialog';
import { BookingErrorView, bookingErrorView } from '../bookings/dialog-errors';
import { peopleText, SearchQuery, slotText } from './search';

/** Title limit — contract B1 (≤ 100) and design-system v1.2 / UX spec v2 §5.2 `maxlength="100"`. */
export const TITLE_MAX_LENGTH = 100;

/** How the dialog was closed without a booking: return focus to the trigger, or to the Available rooms h2. */
export type BookingDialogClose = 'trigger' | 'results';

/**
 * BookingDialog (room-discovery-and-booking.md v2 §5): slot and people come from the last submitted search
 * and are read-only; title optional. B1 is not optimistic; errors are shown inside the dialog (§5.4).
 */
@Component({
  selector: 'app-booking-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ModalDialog, Icon, RouterLink],
  template: `
    <app-modal-dialog
      labelledBy="booking-dialog-title"
      describedBy="booking-dialog-facts"
      testId="booking-dialog"
      (opened)="focusTitle()"
      (dismiss)="close('trigger')"
    >
      <div class="p-4 sm:p-6">
        <div class="flex items-start justify-between gap-4">
          <h2 id="booking-dialog-title" class="pt-2 text-xl font-semibold">Book {{ room().name }}</h2>
          <button
            type="button"
            aria-label="Close"
            class="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-text hover:bg-surface-muted aria-disabled:opacity-60"
            [attr.aria-disabled]="submitting() || null"
            (click)="close('trigger')"
          >
            <app-icon name="x" [size]="20" />
          </button>
        </div>

        <dl id="booking-dialog-facts" class="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          <dt class="text-text-muted">When</dt>
          <dd class="tabular-nums">{{ when() }}</dd>
          <dt class="text-text-muted">People</dt>
          <dd>{{ query().people }}</dd>
          <dt class="text-text-muted">Room</dt>
          <dd>{{ room().name }} · Capacity {{ room().capacity }}</dd>
        </dl>

        <form class="mt-6" novalidate (submit)="submit($event)">
          <label for="booking-title" class="font-medium">Title (optional)</label>
          <input
            #titleField
            id="booking-title"
            type="text"
            autocomplete="off"
            aria-describedby="booking-title-hint"
            [maxLength]="titleMaxLength"
            [class]="inputClass + ' mt-1'"
            [value]="title()"
            (input)="title.set(titleField.value)"
          />
          <p id="booking-title-hint" class="mt-1 text-sm text-text-muted">
            Visible only to you and facility managers.
          </p>

          @if (error(); as err) {
            <div
              #errorBox
              tabindex="-1"
              class="mt-4 flex gap-2 rounded-md border-l-4 border-danger bg-surface p-3 shadow-sm"
              data-testid="dialog-error"
            >
              <app-icon name="circle-alert" [size]="20" class="text-danger" />
              <div>
                <p class="font-semibold" data-testid="dialog-error-heading">{{ err.heading }}</p>
                @if (err.body) {
                  <p class="mt-1" data-testid="dialog-error-body">{{ err.body }}</p>
                }
              </div>
            </div>
          }

          <!-- Mobile: stacked in DOM order (= Tab order), primary last (UX-F2-04, spec v2.1 §5.1). -->
          <div class="mt-6 flex flex-col gap-3 sm:flex-row sm:justify-end">
            @if (showBack()) {
              <button
                type="button"
                [class]="secondary"
                [attr.aria-disabled]="submitting() || null"
                (click)="close('trigger')"
              >
                Back to results
              </button>
            }
            @if (error()?.myBookings) {
              <a routerLink="/bookings" [class]="secondary">View my bookings</a>
            }
            @switch (primary()) {
              @case ('show-available') {
                <button type="button" [class]="primaryClass" (click)="close('results')">Show available rooms</button>
              }
              @case ('retry') {
                <button
                  type="submit"
                  [class]="primaryClass + ' min-w-44'"
                  [attr.aria-busy]="submitting() || null"
                  [attr.aria-disabled]="submitting() || null"
                >
                  {{ submitting() ? 'Booking…' : 'Try again' }}
                </button>
              }
              @case ('confirm') {
                <button
                  type="submit"
                  [class]="primaryClass + ' min-w-44'"
                  [attr.aria-busy]="submitting() || null"
                  [attr.aria-disabled]="submitting() || coolingDown() || null"
                >
                  {{ submitting() ? 'Booking…' : 'Confirm booking' }}
                </button>
              }
            }
          </div>
        </form>
      </div>
    </app-modal-dialog>
  `,
})
export class BookingDialog {
  readonly room = input.required<Room>();
  readonly query = input.required<SearchQuery>();
  /** B1 succeeded. */
  readonly booked = output<Booking>();
  /** Closed without booking. */
  readonly closed = output<BookingDialogClose>();
  /** Re-run the last search in the background (conflict / room gone). */
  readonly refresh = output<void>();

  private readonly api = inject(SpacePulseApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly titleField = viewChild.required<ElementRef<HTMLInputElement>>('titleField');
  private readonly errorBox = viewChild<ElementRef<HTMLElement>>('errorBox');

  protected readonly titleMaxLength = TITLE_MAX_LENGTH;
  protected readonly inputClass = INPUT;
  protected readonly primaryClass = `${BTN_PRIMARY} ${DIALOG_BTN_SIZE}`;
  protected readonly secondary = `${BTN_SECONDARY} ${DIALOG_BTN_SIZE}`;

  protected readonly title = signal('');
  protected readonly submitting = signal(false);
  protected readonly coolingDown = signal(false);
  protected readonly error = signal<BookingErrorView | null>(null);
  private cooldownTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.cooldownTimer));
  }

  protected focusTitle(): void {
    this.titleField().nativeElement.focus();
  }

  protected when(): string {
    return slotText(this.query());
  }

  protected primary(): BookingErrorView['primary'] {
    const err = this.error();
    return err === null ? 'confirm' : err.primary;
  }

  protected showBack(): boolean {
    const err = this.error();
    return err === null || err.back;
  }

  protected close(target: BookingDialogClose): void {
    if (this.submitting()) return; // Esc / ✕ / Back ignored while submitting (§5.2)
    this.closed.emit(target);
  }

  protected submit(event: Event): void {
    event.preventDefault();
    const action = this.primary();
    if (this.submitting() || this.coolingDown() || (action !== 'confirm' && action !== 'retry')) return;

    const query = this.query();
    const title = this.title().trim();
    const request: CreateBookingRequest = {
      roomId: this.room().roomId,
      startUtc: query.startUtc,
      endUtc: query.endUtc,
      attendees: query.people,
      ...(title === '' ? {} : { title }),
    };
    this.submitting.set(true);
    this.api
      .createBooking(request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (booking) => {
          this.submitting.set(false);
          this.booked.emit(booking);
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          const apiError = asApiError(err);
          if (apiError.kind === 'unauthorized') return; // interceptor ends the session
          const view = bookingErrorView(apiError, this.room().name);
          this.error.set(view);
          if (view.cooldownMs > 0) {
            this.coolingDown.set(true);
            clearTimeout(this.cooldownTimer);
            this.cooldownTimer = setTimeout(() => this.coolingDown.set(false), view.cooldownMs);
          }
          if (view.refresh) this.refresh.emit();
          afterNextRender(() => this.errorBox()?.nativeElement.focus(), { injector: this.injector });
        },
      });
  }
}

/** "Tue 1 Dec, 10:30–11:30 · 4 people · Sprint review" (success notice body, §5.3). */
export function bookedSummary(query: SearchQuery, title: string | null): string {
  const parts = [slotText(query), peopleText(query.people)];
  if (title) parts.push(title);
  return parts.join(' · ');
}
