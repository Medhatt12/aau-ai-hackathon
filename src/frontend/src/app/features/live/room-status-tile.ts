import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { EvidenceBadge } from '../../shared/ui/evidence-badge';
import { Icon } from '../../shared/ui/icon';
import { HeadlineKind, TileView, UNCONFIRMED_MARKER } from './board';
import { ModeValue } from './mode-value';

export interface TileChange {
  readonly seq: number;
  /** "10:11:31" */
  readonly at: string;
}

/** Literal class strings (Tailwind scans source): tile border/fill and StatusBadge per headline (design-system §3.2). */
const TILE: Readonly<Record<HeadlineKind, string>> = {
  free: 'border-solid border-status-free bg-surface',
  occupied: 'border-solid border-status-occupied bg-surface',
  reserved: 'border-solid border-status-reserved bg-surface',
  unknown: 'border-dashed border-status-unknown bg-status-unknown-subtle',
};
const BADGE: Readonly<Record<HeadlineKind, string>> = {
  free: 'border-solid border-status-free bg-status-free-subtle text-status-free',
  occupied: 'border-solid border-status-occupied bg-status-occupied-subtle text-status-occupied',
  reserved: 'border-solid border-status-reserved bg-status-reserved-subtle text-status-reserved',
  unknown: 'border-dashed border-status-unknown bg-status-unknown-subtle text-status-unknown',
};

/**
 * RoomStatusTile (live-status-board v2 §4, design-system v1.4 §10.1). Non-interactive `article`; the headline is
 * the only coloured element (icon + text, dashed border for Unknown); Booking / Occupancy values are plain text.
 * No booker name, title or person count (BR-009).
 */
@Component({
  selector: 'app-room-status-tile',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [EvidenceBadge, Icon, ModeValue],
  host: { class: 'block h-full' },
  template: `
    @let t = tile();
    <article
      [attr.aria-labelledby]="headingId()"
      [class]="'relative isolate flex h-full flex-col gap-3 rounded-lg border-2 p-4 lg:p-6 ' + tileClasses()"
      data-testid="room-tile"
      [attr.data-room]="t.roomId"
      [attr.data-headline]="t.headline.kind"
    >
      @if (change(); as c) {
        @if (!reducedMotion()) {
          @for (seq of [c.seq]; track seq) {
            <div aria-hidden="true" class="sp-status-changed absolute inset-0 -z-10 rounded-lg"></div>
          }
        }
      }
      <div class="flex flex-wrap items-start justify-between gap-2">
        <h3 [id]="headingId()" class="text-xl font-semibold text-text">{{ t.name }}</h3>
        @if (t.evidence !== null) {
          <app-evidence-badge [evidence]="t.evidence" />
        }
      </div>
      <p class="-mt-2 text-sm text-text-muted" data-testid="tile-capacity">{{ t.capacity }}</p>
      <p class="flex flex-wrap items-center gap-x-2 gap-y-1">
        <span
          [class]="'inline-flex min-h-7 items-center gap-1.5 rounded-sm border-2 px-2 text-sm font-semibold ' + badgeClasses()"
          data-testid="tile-headline"
        >
          <app-icon [name]="t.headline.icon" />{{ t.headline.label }}
        </span>
        @if (t.headline.reason; as reason) {
          <span class="text-sm text-text" data-testid="tile-reason">{{ reason }}</span>
        }
      </p>
      <dl class="grid grid-cols-[minmax(5.5rem,auto)_1fr] gap-x-3 gap-y-1">
        <dt class="text-sm text-text-muted">Booking</dt>
        <dd class="font-medium text-text" data-testid="tile-booking">{{ t.booking }}</dd>
        <dt class="text-sm text-text-muted">Occupancy</dt>
        <dd class="flex items-center gap-1 font-medium text-text" data-testid="tile-occupancy">
          @if (t.occupancyUnknown) {
            <app-icon name="circle-help" />
          }
          {{ t.occupancy }}
        </dd>
        <dt class="text-sm text-text-muted">Noise</dt>
        <dd data-testid="tile-noise" [attr.data-noise]="t.noise.level">
          <span
            [class]="'inline-flex min-h-6 items-center rounded-sm border-2 px-2 text-sm font-medium text-text ' + noiseClasses()"
          >
            <span aria-hidden="true" data-testid="tile-noise-text">{{ t.noise.text }}</span
            ><span class="sr-only">{{ t.noise.spoken }}</span>
          </span>
        </dd>
        <dt class="text-sm text-text-muted">Mode</dt>
        <dd
          class="flex flex-wrap items-center gap-x-2 gap-y-1"
          data-testid="tile-mode"
          [attr.data-mode-state]="t.mode.state ?? t.mode.kind"
        >
          <app-mode-value [mode]="t.mode" [showEvidence]="true" [showReason]="true" />
        </dd>
      </dl>
      @if (t.unconfirmed) {
        <p
          class="flex w-fit items-center gap-1.5 rounded-sm border border-status-ghost bg-status-ghost-subtle px-2 py-0.5 text-sm font-medium text-text"
          data-testid="tile-flag"
        >
          <app-icon name="circle-alert" class="text-status-ghost" />{{ marker }}
        </p>
      }
      <dl class="grid grid-cols-[minmax(5.5rem,auto)_1fr] gap-x-3">
        <dt class="text-sm text-text-muted">Updated</dt>
        <dd class="text-sm whitespace-nowrap text-text-muted tabular-nums" data-testid="tile-updated">
          @if (t.updated; as u) {
            <time [attr.datetime]="u.iso">{{ u.text }}</time>
          } @else {
            <span aria-hidden="true">—</span><span class="sr-only">not available</span>
          }
        </dd>
      </dl>
      @if (change(); as c) {
        @if (reducedMotion()) {
          <p class="text-sm text-text-muted tabular-nums" data-testid="tile-changed">Changed {{ c.at }}</p>
        }
      }
    </article>
  `,
})
export class RoomStatusTile {
  readonly tile = input.required<TileView>();
  readonly change = input<TileChange | null>(null);
  readonly reducedMotion = input(false);

  protected readonly marker = UNCONFIRMED_MARKER;
  protected readonly headingId = computed(() => `room-${this.tile().roomId}-name`);
  protected readonly tileClasses = computed(() => TILE[this.tile().headline.kind]);
  protected readonly badgeClasses = computed(() => BADGE[this.tile().headline.kind]);
  /** Neutral outlined chip (not colour-coded — the headline stays the only coloured element); Unknown dashed. */
  protected readonly noiseClasses = computed(() =>
    this.tile().noise.level === 'Unknown'
      ? 'border-dashed border-border-strong bg-surface'
      : 'border-solid border-border-strong bg-surface',
  );
}
