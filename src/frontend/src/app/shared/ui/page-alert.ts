import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { Icon } from './icon';

/**
 * Inline page Alert (error) with at most one action (design-system §10 Toast/Alert).
 *
 * `role="alert"` is used only when the error results from a user action (e.g. "Try again"):
 * pass a new `announceSeq` number for every such failure. `null` (initial load / background
 * refresh) renders static text without a live role (UX-04). Only the message element is
 * re-created; the container and action button stay stable so keyboard focus is never lost.
 */
@Component({
  selector: 'app-page-alert',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  template: `
    <div
      class="flex flex-wrap items-center gap-3 rounded-md border-l-4 border-danger bg-surface p-4 shadow-sm"
      data-testid="page-alert"
    >
      <app-icon name="circle-alert" [size]="20" class="text-danger" />
      @if (announceSeq() === null) {
        <p class="text-text" data-testid="page-alert-message">{{ message() }}</p>
      } @else {
        @for (seq of [announceSeq()]; track seq) {
          <p role="alert" class="text-text" data-testid="page-alert-message">{{ message() }}</p>
        }
      }
      @if (actionLabel(); as label) {
        <button
          type="button"
          class="min-h-11 rounded-md border border-border-strong bg-surface px-4 font-medium text-text hover:bg-surface-muted"
          [attr.aria-busy]="busy() || null"
          (click)="action.emit()"
        >
          {{ label }}
        </button>
      }
    </div>
  `,
})
export class PageAlert {
  readonly message = input.required<string>();
  readonly actionLabel = input<string | null>(null);
  /** Non-null only for errors caused by a user action; a new value re-announces the message. */
  readonly announceSeq = input<number | null>(null);
  readonly busy = input(false);
  readonly action = output<void>();
}
