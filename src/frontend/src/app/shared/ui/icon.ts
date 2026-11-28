import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/*
 * Minimal inline icon set. Geometry follows Lucide icons (https://lucide.dev, ISC License,
 * Copyright (c) Lucide Contributors) — only the icons named in the UX spec are included,
 * avoiding a new dependency for ITER-00. Icons are always decorative (`aria-hidden`).
 */
type Shape =
  | { readonly t: 'path'; readonly d: string }
  | { readonly t: 'circle'; readonly cx: number; readonly cy: number; readonly r: number }
  | {
      readonly t: 'rect';
      readonly x: number;
      readonly y: number;
      readonly w: number;
      readonly h: number;
      readonly rx: number;
    };

const circle10: Shape = { t: 'circle', cx: 12, cy: 12, r: 10 };
const calendarBase: readonly Shape[] = [
  { t: 'path', d: 'M8 2v4' },
  { t: 'path', d: 'M16 2v4' },
  { t: 'rect', x: 3, y: 4, w: 18, h: 18, rx: 2 },
  { t: 'path', d: 'M3 10h18' },
];

const ICONS = {
  calendar: [...calendarBase],
  'calendar-check': [...calendarBase, { t: 'path', d: 'm9 16 2 2 4-4' }],
  'calendar-x': [...calendarBase, { t: 'path', d: 'm14 14-4 4' }, { t: 'path', d: 'm10 14 4 4' }],
  'calendar-clock': [
    { t: 'path', d: 'M21 7.5V6a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h3.5' },
    { t: 'path', d: 'M16 2v4' },
    { t: 'path', d: 'M8 2v4' },
    { t: 'path', d: 'M3 10h5' },
    { t: 'path', d: 'M17.5 17.5 16 16.3V14' },
    { t: 'circle', cx: 16, cy: 16, r: 6 },
  ],
  'circle-dot': [circle10, { t: 'circle', cx: 12, cy: 12, r: 1 }],
  hourglass: [
    { t: 'path', d: 'M5 22h14' },
    { t: 'path', d: 'M5 2h14' },
    { t: 'path', d: 'M17 22v-4.172a2 2 0 0 0-.586-1.414L12 12l-4.414 4.414A2 2 0 0 0 7 17.828V22' },
    { t: 'path', d: 'M7 2v4.172a2 2 0 0 0 .586 1.414L12 12l4.414-4.414A2 2 0 0 0 17 6.172V2' },
  ],
  lock: [
    { t: 'rect', x: 3, y: 11, w: 18, h: 11, rx: 2 },
    { t: 'path', d: 'M7 11V7a5 5 0 0 1 10 0v4' },
  ],
  user: [
    { t: 'path', d: 'M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2' },
    { t: 'circle', cx: 12, cy: 7, r: 4 },
  ],
  check: [{ t: 'path', d: 'M20 6 9 17l-5-5' }],
  'timer-off': [
    { t: 'path', d: 'M10 2h4' },
    { t: 'path', d: 'M4.6 11a8 8 0 0 0 1.7 8.7 8 8 0 0 0 8.7 1.7' },
    { t: 'path', d: 'M7.4 7.4a8 8 0 0 1 10.3 1 8 8 0 0 1 .9 10.2' },
    { t: 'path', d: 'm2 2 20 20' },
    { t: 'path', d: 'M12 12v-2' },
  ],
  'arrow-left': [
    { t: 'path', d: 'm12 19-7-7 7-7' },
    { t: 'path', d: 'M19 12H5' },
  ],
  'chevron-left': [{ t: 'path', d: 'm15 18-6-6 6-6' }],
  'chevron-right': [{ t: 'path', d: 'm9 18 6-6-6-6' }],
  x: [
    { t: 'path', d: 'M18 6 6 18' },
    { t: 'path', d: 'm6 6 12 12' },
  ],
  'circle-alert': [circle10, { t: 'path', d: 'M12 8v4' }, { t: 'path', d: 'M12 16h.01' }],
  info: [circle10, { t: 'path', d: 'M12 16v-4' }, { t: 'path', d: 'M12 8h.01' }],
  'circle-check': [circle10, { t: 'path', d: 'm9 12 2 2 4-4' }],
  'circle-help': [
    circle10,
    { t: 'path', d: 'M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3' },
    { t: 'path', d: 'M12 17h.01' },
  ],
  wifi: [
    { t: 'path', d: 'M12 20h.01' },
    { t: 'path', d: 'M2 8.82a15 15 0 0 1 20 0' },
    { t: 'path', d: 'M5 12.859a10 10 0 0 1 14 0' },
    { t: 'path', d: 'M8.5 16.429a5 5 0 0 1 7 0' },
  ],
  'wifi-off': [
    { t: 'path', d: 'M12 20h.01' },
    { t: 'path', d: 'M8.5 16.429a5 5 0 0 1 7 0' },
    { t: 'path', d: 'M5 12.859a10 10 0 0 1 5.17-2.69' },
    { t: 'path', d: 'M19 12.859a10 10 0 0 0-2.007-1.523' },
    { t: 'path', d: 'M2 8.82a15 15 0 0 1 4.177-2.643' },
    { t: 'path', d: 'M22 8.82a15 15 0 0 0-11.288-3.764' },
    { t: 'path', d: 'm2 2 20 20' },
  ],
  users: [
    { t: 'path', d: 'M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2' },
    { t: 'circle', cx: 9, cy: 7, r: 4 },
    { t: 'path', d: 'M22 21v-2a4 4 0 0 0-3-3.87' },
    { t: 'path', d: 'M16 3.13a4 4 0 0 1 0 7.75' },
  ],
  'log-out': [
    { t: 'path', d: 'M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4' },
    { t: 'path', d: 'm16 17 5-5-5-5' },
    { t: 'path', d: 'M21 12H9' },
  ],
  'cloud-off': [
    { t: 'path', d: 'm2 2 20 20' },
    { t: 'path', d: 'M5.782 5.782A7 7 0 0 0 9 19h8.5a4.5 4.5 0 0 0 1.307-.193' },
    { t: 'path', d: 'M21.532 16.5A4.5 4.5 0 0 0 17.5 10h-1.79A7.008 7.008 0 0 0 10 5.07' },
  ],
  cpu: [
    { t: 'rect', x: 4, y: 4, w: 16, h: 16, rx: 2 },
    { t: 'rect', x: 9, y: 9, w: 6, h: 6, rx: 1 },
    { t: 'path', d: 'M15 2v2M15 20v2M2 15h2M2 9h2M20 15h2M20 9h2M9 2v2M9 20v2' },
  ],
  'radio-tower': [
    { t: 'path', d: 'M4.9 16.1C1 12.2 1 5.8 4.9 1.9' },
    { t: 'path', d: 'M7.8 4.7a6.14 6.14 0 0 0-.8 7.5' },
    { t: 'circle', cx: 12, cy: 9, r: 2 },
    { t: 'path', d: 'M16.2 4.8c2 2 2.26 5.11.8 7.47' },
    { t: 'path', d: 'M19.1 1.9a9.96 9.96 0 0 1 0 14.1' },
    { t: 'path', d: 'M9.5 18h5' },
    { t: 'path', d: 'm8 22 4-11 4 11' },
  ],
  'flask-conical': [
    {
      t: 'path',
      d: 'M10 2v7.527a2 2 0 0 1-.211.896L4.72 20.55a1 1 0 0 0 .9 1.45h12.76a1 1 0 0 0 .9-1.45l-5.069-10.127A2 2 0 0 1 14 9.527V2',
    },
    { t: 'path', d: 'M8.5 2h7' },
    { t: 'path', d: 'M7 16h10' },
  ],
} as const satisfies Record<string, readonly Shape[]>;

export type IconName = keyof typeof ICONS;

@Component({
  selector: 'app-icon',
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
      @for (shape of shapes(); track $index) {
        @switch (shape.t) {
          @case ('path') {
            <path [attr.d]="shape.d" />
          }
          @case ('circle') {
            <circle [attr.cx]="shape.cx" [attr.cy]="shape.cy" [attr.r]="shape.r" />
          }
          @case ('rect') {
            <rect
              [attr.x]="shape.x"
              [attr.y]="shape.y"
              [attr.width]="shape.w"
              [attr.height]="shape.h"
              [attr.rx]="shape.rx"
            />
          }
        }
      }
    </svg>
  `,
})
export class Icon {
  readonly name = input.required<IconName>();
  readonly size = input(16);
  protected readonly shapes = computed<readonly Shape[]>(() => ICONS[this.name()]);
}
