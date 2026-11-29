import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/*
 * Icons for the Eco/Comfort mode and the dashboard Refresh button (design-system v1.5: leaf, thermometer,
 * refresh-cw). Geometry follows Lucide icons (https://lucide.dev, ISC License, Copyright (c) Lucide
 * Contributors). Kept local to the feature because the shared icon set (`shared/ui/icon.ts`) is outside the
 * ITER-04-T03 allow-list; same rendering contract as `app-icon` (decorative, `aria-hidden`).
 */
const ECO_ICONS = {
  leaf: [
    'M11 20A7 7 0 0 1 9.8 6.1C15.5 5 17 4.48 19 2c1 2 2 4.18 2 8 0 5.5-4.78 10-10 10Z',
    'M2 21c0-3 1.85-5.36 5.08-6C9.5 14.52 12 13 13 12',
  ],
  thermometer: ['M14 4v10.54a4 4 0 1 1-4 0V4a2 2 0 0 1 4 0Z'],
  'refresh-cw': [
    'M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8',
    'M21 3v5h-5',
    'M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16',
    'M8 16H3v5',
  ],
} as const satisfies Record<string, readonly string[]>;

export type EcoIconName = keyof typeof ECO_ICONS;

@Component({
  selector: 'app-eco-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'inline-flex shrink-0', 'aria-hidden': 'true' },
  template: `
    <svg
      xmlns="http://www.w3.org/2000/svg"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      stroke-width="2"
      stroke-linecap="round"
      stroke-linejoin="round"
      focusable="false"
      [attr.width]="size()"
      [attr.height]="size()"
    >
      @for (d of paths(); track $index) {
        <path [attr.d]="d" />
      }
    </svg>
  `,
})
export class EcoIcon {
  readonly name = input.required<EcoIconName>();
  readonly size = input(16);
  protected readonly paths = computed<readonly string[]>(() => ECO_ICONS[this.name()]);
}
