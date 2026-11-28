import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { Icon, IconName } from './icon';

/** Paused (warning) and restored (success). No "Live updates unavailable" state (ARCH-DEC-ITER02-31). */
export type LiveBannerVariant = 'warning' | 'success';

const VARIANTS: Readonly<Record<LiveBannerVariant, { readonly icon: IconName; readonly border: string; readonly ink: string }>> =
  {
    warning: { icon: 'wifi-off', border: 'border-warning', ink: 'text-warning' },
    success: { icon: 'circle-check', border: 'border-success', ink: 'text-success' },
  };

/**
 * In-page LiveConnectionBanner (design-system v1.4 §10.1): placed inside `main`, never in the shell banner slot,
 * so it never competes with the ApiConnectionBanner. Static — no live role; pages announce paused / restored once
 * via the global polite announcer. Used by the live board and (as a Notice) by My bookings.
 */
@Component({
  selector: 'app-live-connection-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  host: { class: 'block' },
  template: `
    <div
      [class]="'flex items-start gap-2 rounded-md border-l-4 bg-surface p-3 shadow-sm ' + variantView().border"
      data-testid="live-banner"
      [attr.data-variant]="variant()"
    >
      <app-icon [name]="variantView().icon" [size]="20" [class]="variantView().ink" />
      <p class="text-text">{{ message() }}</p>
    </div>
  `,
})
export class LiveConnectionBanner {
  readonly variant = input.required<LiveBannerVariant>();
  readonly message = input.required<string>();
  protected readonly variantView = computed(() => VARIANTS[this.variant()]);
}
