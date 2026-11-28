import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { BTN_PRIMARY, BTN_SECONDARY_DANGER } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { CardLine, CardState, StatusView } from './my-bookings';

export interface BookingCardView {
  readonly booking: Booking;
  readonly roomName: string;
  /** "Tue 1 Dec" */
  readonly date: string;
  /** "10:30–11:30" */
  readonly range: string;
  /** "4 people" / "1 person" */
  readonly people: string;
  readonly state: CardState;
  readonly status: StatusView;
  /** Extra lines below the status line, in spec order (my-bookings v3 §10.2). */
  readonly lines: readonly CardLine[];
  readonly cancellable: boolean;
  readonly checkInOffered: boolean;
  readonly checkingIn: boolean;
  /** 429 cooldown: Check in stays `aria-disabled`. */
  readonly checkInCooldown: boolean;
  /** CardError text (`role="alert"`), if any. */
  readonly error: string | null;
}

/**
 * Booking card (my-bookings-check-in-release.md v3 §5, §10). Title and cancel reason are user text and are
 * rendered only through interpolation (SR-BKG-14). The status line is the focus target after a cancel/check-in.
 * Status icons stay `text-text-muted` (no room-status colour tokens on booking cards).
 */
@Component({
  selector: 'app-booking-card',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    @let c = card();
    <article
      class="rounded-lg bg-surface p-4 shadow-sm lg:p-6"
      data-testid="booking-card"
      [attr.data-booking-card]="c.booking.bookingId"
      [attr.data-state]="c.state"
    >
      <div class="flex flex-col gap-3 md:flex-row md:items-start md:justify-between">
        <div class="min-w-0">
          <h3 class="text-lg font-medium text-text">{{ c.roomName }}</h3>
          <p class="text-text tabular-nums" data-testid="booking-when">
            {{ c.date }} · <span class="whitespace-nowrap">{{ c.range }}</span> · {{ c.people }}
          </p>
          @if (c.booking.title; as title) {
            <p class="text-sm break-words text-text-muted" data-testid="booking-title">{{ title }}</p>
          }
          <p
            tabindex="-1"
            class="mt-2 flex w-fit items-center gap-2"
            [attr.data-booking-status]="c.booking.bookingId"
            data-testid="booking-status"
          >
            <app-icon [name]="c.status.icon" class="text-text-muted" /><span class="font-medium text-text">{{
              c.status.label
            }}</span>
          </p>
          @for (l of c.lines; track l.kind) {
            @switch (l.kind) {
              @case ('checkin-helper') {
                <p class="mt-1 flex items-start gap-2 text-sm font-medium text-text" data-testid="checkin-helper">
                  <app-icon name="hourglass" class="mt-0.5 text-warning" /><span>{{ l.segments[0] }}</span>
                </p>
              }
              @case ('window') {
                <p class="mt-1 text-sm text-text-muted tabular-nums" data-testid="checkin-window">
                  @for (s of l.segments; track $index) {
                    @if (!$first) {
                      ·
                    }
                    <span class="whitespace-nowrap">{{ s }}</span>
                  }
                </p>
              }
              @case ('started-helper') {
                <p class="mt-1 text-sm text-text-muted" data-testid="started-helper">{{ l.segments[0] }}</p>
              }
              @case ('flag') {
                <p class="text-sm text-text-muted" data-testid="booking-flag">{{ l.segments[0] }}</p>
              }
              @default {
                <p class="mt-1 text-sm text-text" [attr.data-testid]="l.kind">{{ l.segments[0] }}</p>
              }
            }
          }
          @if (c.booking.cancelReason; as reason) {
            <p class="mt-1 text-sm break-words text-text-muted" data-testid="cancel-reason">Reason: {{ reason }}</p>
          }
        </div>
        @if (c.checkInOffered || c.cancellable) {
          <div class="flex shrink-0 flex-col gap-2">
            @if (c.checkInOffered) {
              <button
                type="button"
                [class]="primary"
                [attr.aria-busy]="c.checkingIn || null"
                [attr.aria-disabled]="c.checkingIn || c.checkInCooldown || null"
                [attr.data-check-in]="c.booking.bookingId"
                (click)="onCheckIn()"
              >
                {{ c.checkingIn ? 'Checking in…' : 'Check in'
                }}<span class="sr-only">, {{ c.roomName }}, {{ c.date }} {{ c.range }}</span>
              </button>
            }
            @if (c.cancellable) {
              <button
                type="button"
                [class]="dangerSecondary"
                [attr.aria-disabled]="c.checkingIn || null"
                [attr.data-cancel-booking]="c.booking.bookingId"
                (click)="onCancel()"
              >
                Cancel booking<span class="sr-only">, {{ c.roomName }}, {{ c.date }} {{ c.range }}</span>
              </button>
            }
          </div>
        }
      </div>
      @if (c.error; as message) {
        <p role="alert" class="mt-3 flex items-start gap-2 text-sm text-danger" data-testid="card-error">
          <app-icon name="circle-alert" class="mt-0.5" /><span>{{ message }}</span>
        </p>
      }
    </article>
  `,
})
export class BookingCard {
  readonly card = input.required<BookingCardView>();
  readonly cancel = output<void>();
  readonly checkIn = output<void>();
  protected readonly primary = `${BTN_PRIMARY} min-h-11 w-full md:min-h-10`;
  protected readonly dangerSecondary = `${BTN_SECONDARY_DANGER} min-h-11 w-full md:min-h-10`;

  protected onCheckIn(): void {
    const c = this.card();
    if (c.checkingIn || c.checkInCooldown) return;
    this.checkIn.emit();
  }

  protected onCancel(): void {
    if (this.card().checkingIn) return;
    this.cancel.emit();
  }
}
