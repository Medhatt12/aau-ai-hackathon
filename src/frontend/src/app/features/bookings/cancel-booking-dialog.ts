import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Booking } from '../../contracts/rest-spacepulse-api-v1';
import { asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { BTN_DANGER, BTN_SECONDARY, DIALOG_BTN_SIZE } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { ModalDialog } from '../../shared/ui/modal-dialog';
import { CancelErrorView, cancelErrorView, CancelVariant, REASON_REQUIRED } from './dialog-errors';

/** B4 reason limit (contract ≤ 200 chars). */
export const REASON_MAX_LENGTH = 200;

/** SR-BKG-17 UI hint for the FacilityManager cancel reason. */
export const REASON_HINT = 'State an operational reason; do not include personal or health information.';

/**
 * Cancel dialog for both flows:
 * - `own` — My bookings (my-bookings-check-in-release.md v2 §6): B4 `{}`, initial focus "Keep booking".
 * - `on-behalf` — FacilityManager on the room schedule (room-discovery-and-booking.md v2 §6.3): reason required,
 *   initial focus on Reason.
 * Not optimistic; errors stay inside the dialog (DialogError, focused).
 */
@Component({
  selector: 'app-cancel-booking-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ModalDialog, Icon],
  template: `
    <app-modal-dialog
      labelledBy="cancel-dialog-title"
      describedBy="cancel-dialog-body"
      testId="cancel-dialog"
      (opened)="focusInitial()"
      (dismiss)="close()"
    >
      <form class="p-4 sm:p-6" novalidate (submit)="submit($event)">
        <div class="flex items-start justify-between gap-4">
          <h2 id="cancel-dialog-title" class="pt-2 text-xl font-semibold">{{ heading() }}</h2>
          <button
            type="button"
            aria-label="Close"
            class="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md text-text hover:bg-surface-muted aria-disabled:opacity-60"
            [attr.aria-disabled]="submitting() || null"
            (click)="close()"
          >
            <app-icon name="x" [size]="20" />
          </button>
        </div>
        <div id="cancel-dialog-body" class="mt-2">
          <p class="break-words tabular-nums" data-testid="cancel-dialog-summary">{{ summary() }}</p>
          <p class="mt-2 text-text-muted">{{ body() }}</p>
        </div>

        @if (variant() === 'on-behalf') {
          <div class="mt-4">
            <label for="cancel-reason" class="font-medium">Reason (required)</label>
            <p id="cancel-reason-hint" class="text-sm text-text-muted">{{ reasonHint }}</p>
            <textarea
              #reasonInput
              id="cancel-reason"
              rows="3"
              class="mt-1 block w-full rounded-md border border-border-strong bg-surface px-3 py-2 text-base text-text aria-[invalid=true]:border-2 aria-[invalid=true]:border-danger"
              [maxLength]="reasonMaxLength"
              [value]="reason()"
              [attr.aria-invalid]="fieldError() ? 'true' : null"
              [attr.aria-describedby]="fieldError() ? 'cancel-reason-hint cancel-reason-error' : 'cancel-reason-hint'"
              (input)="reason.set(reasonInput.value)"
            ></textarea>
            @if (fieldError(); as msg) {
              <p id="cancel-reason-error" class="mt-1 flex items-start gap-1 text-danger">
                <app-icon name="circle-alert" class="mt-1" />{{ msg }}
              </p>
            }
          </div>
        }

        @if (error()?.message; as message) {
          <div
            #errorBox
            tabindex="-1"
            class="mt-4 flex gap-2 rounded-md border-l-4 border-danger bg-surface p-3 shadow-sm"
            data-testid="dialog-error"
          >
            <app-icon name="circle-alert" [size]="20" class="text-danger" />
            <p>{{ message }}</p>
          </div>
        }

        <div class="mt-6 flex flex-col gap-3 sm:flex-row sm:justify-end">
          <button
            #keepButton
            type="button"
            [class]="secondary"
            [attr.aria-disabled]="submitting() || null"
            (click)="close()"
          >
            {{ primary() === null ? 'Close' : 'Keep booking' }}
          </button>
          @if (primary() !== null) {
            <button
              type="submit"
              [class]="danger + ' min-w-40'"
              [attr.aria-busy]="submitting() || null"
              [attr.aria-disabled]="submitting() || coolingDown() || null"
            >
              {{ submitting() ? 'Cancelling…' : primary() === 'retry' ? 'Try again' : 'Cancel booking' }}
            </button>
          }
        </div>
      </form>
    </app-modal-dialog>
  `,
})
export class CancelBookingDialog {
  readonly variant = input.required<CancelVariant>();
  readonly bookingId = input.required<string>();
  readonly heading = input.required<string>();
  /** "Vega · Tue 1 Dec, 10:30–11:30" (+ " · title" for the FM variant). */
  readonly summary = input.required<string>();
  /** Booker display name (FM variant); null → "The booker". */
  readonly bookerName = input<string | null>(null);

  readonly cancelled = output<Booking>();
  readonly closed = output<void>();
  /** The list/schedule must be re-fetched (409 invalid-state, 404). */
  readonly reload = output<void>();

  private readonly api = inject(SpacePulseApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly reasonInput = viewChild<ElementRef<HTMLTextAreaElement>>('reasonInput');
  private readonly keepButton = viewChild.required<ElementRef<HTMLButtonElement>>('keepButton');
  private readonly errorBox = viewChild<ElementRef<HTMLElement>>('errorBox');

  protected readonly reasonMaxLength = REASON_MAX_LENGTH;
  protected readonly reasonHint = REASON_HINT;
  protected readonly secondary = `${BTN_SECONDARY} ${DIALOG_BTN_SIZE}`;
  protected readonly danger = `${BTN_DANGER} ${DIALOG_BTN_SIZE}`;

  protected readonly reason = signal('');
  protected readonly submitting = signal(false);
  protected readonly coolingDown = signal(false);
  protected readonly error = signal<CancelErrorView | null>(null);
  protected readonly fieldError = signal<string | null>(null);
  private cooldownTimer: ReturnType<typeof setTimeout> | undefined;

  protected readonly body = computed(() => {
    const base = 'The room becomes available to others right away.';
    if (this.variant() === 'own') return base;
    const who = this.bookerName() ?? 'The booker';
    return `${base} ${who} will see your reason in My bookings.`;
  });

  protected readonly primary = computed(() => {
    const err = this.error();
    return err === null ? 'cancel' : err.primary;
  });

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.cooldownTimer));
  }

  protected focusInitial(): void {
    if (this.variant() === 'on-behalf') this.reasonInput()?.nativeElement.focus();
    else this.keepButton().nativeElement.focus();
  }

  protected close(): void {
    if (this.submitting()) return; // Esc / ✕ / Keep ignored while submitting
    this.closed.emit();
  }

  protected submit(event: Event): void {
    event.preventDefault();
    if (this.submitting() || this.coolingDown() || this.primary() === null) return;

    let request = {};
    if (this.variant() === 'on-behalf') {
      const reason = this.reason().trim();
      if (reason === '') {
        this.showFieldError(REASON_REQUIRED);
        return;
      }
      request = { reason };
    }
    this.fieldError.set(null);
    this.submitting.set(true);
    this.api
      .cancelBooking(this.bookingId(), request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (booking) => {
          this.submitting.set(false);
          this.cancelled.emit(booking);
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          const apiError = asApiError(err);
          if (apiError.kind === 'unauthorized') return; // interceptor ends the session
          const view = cancelErrorView(apiError, this.variant());
          if (view.fieldError) {
            this.error.set(null);
            this.showFieldError(view.fieldError);
            return;
          }
          this.error.set(view);
          if (view.cooldownMs > 0) {
            this.coolingDown.set(true);
            clearTimeout(this.cooldownTimer);
            this.cooldownTimer = setTimeout(() => this.coolingDown.set(false), view.cooldownMs);
          }
          if (view.reload) this.reload.emit();
          afterNextRender(() => this.errorBox()?.nativeElement.focus(), { injector: this.injector });
        },
      });
  }

  private showFieldError(message: string): void {
    this.fieldError.set(message);
    afterNextRender(() => this.reasonInput()?.nativeElement.focus(), { injector: this.injector });
  }
}
