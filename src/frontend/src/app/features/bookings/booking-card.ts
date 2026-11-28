import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { BTN_SECONDARY_DANGER } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { StatusView, UNCONFIRMED_TEXT } from './my-bookings';

export interface BookingCardView {
  readonly booking: Booking;
  readonly roomName: string;
  /** "Tue 1 Dec" */
  readonly date: string;
  /** "10:30–11:30" */
  readonly range: string;
  /** "4 people" / "1 person" */
  readonly people: string;
  readonly status: StatusView;
  readonly unconfirmed: boolean;
  readonly cancellable: boolean;
  readonly started: boolean;
}

/**
 * Booking card (my-bookings-check-in-release.md v2 §5). Title and cancel reason are user text and are
 * rendered only through interpolation (SR-BKG-14). The status line is the focus target after a cancel.
 */
@Component({
  selector: 'app-booking-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <article
      class="flex flex-col gap-3 rounded-lg bg-surface p-4 shadow-sm md:flex-row md:items-start md:justify-between lg:p-6"
      data-testid="booking-card"
    >
      <div class="min-w-0">
        <h3 class="text-lg font-medium text-text">{{ card().roomName }}</h3>
        <p class="text-text tabular-nums" data-testid="booking-when">
          {{ card().date }} · <span class="whitespace-nowrap">{{ card().range }}</span> · {{ card().people }}
        </p>
        @if (card().booking.title; as title) {
          <p class="text-sm break-words text-text-muted" data-testid="booking-title">{{ title }}</p>
        }
        <p
          tabindex="-1"
          class="mt-2 flex w-fit items-center gap-2"
          [attr.data-booking-status]="card().booking.bookingId"
          data-testid="booking-status"
        >
          <app-icon [name]="card().status.icon" class="text-text-muted" /><span class="font-medium text-text">{{
            card().status.label
          }}</span>
        </p>
        @if (card().unconfirmed) {
          <p class="text-sm text-text-muted" data-testid="booking-flag">{{ unconfirmedText }}</p>
        }
        @if (card().booking.cancelReason; as reason) {
          <p class="mt-1 text-sm break-words text-text-muted" data-testid="cancel-reason">Reason: {{ reason }}</p>
        }
        @if (card().started) {
          <p class="mt-1 text-sm text-text-muted" data-testid="started-helper">Started — can no longer be cancelled.</p>
        }
      </div>
      @if (card().cancellable) {
        <button
          type="button"
          [class]="dangerSecondary"
          [attr.data-cancel-booking]="card().booking.bookingId"
          (click)="cancel.emit()"
        >
          Cancel booking<span class="sr-only">, {{ card().roomName }}, {{ card().date }} {{ card().range }}</span>
        </button>
      }
    </article>
  `,
})
export class BookingCard {
  readonly card = input.required<BookingCardView>();
  readonly cancel = output<void>();
  protected readonly unconfirmedText = UNCONFIRMED_TEXT;
  protected readonly dangerSecondary = `${BTN_SECONDARY_DANGER} min-h-11 w-full shrink-0 md:min-h-10 md:w-auto`;
}
