import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  ElementRef,
  inject,
  Injectable,
  Injector,
  signal,
  untracked,
} from '@angular/core';
import { Announcer } from '../../core/a11y/announcer';
import { PageHeading } from '../../core/a11y/page-heading';
import { LiveHub } from '../../core/realtime/live-hub';
import { TimersService } from '../../core/settings/timers.service';
import { formatOrgClockSeconds } from '../../shared/time/org-time';
import { BTN_SECONDARY } from '../../shared/ui/button-classes';
import { Icon } from '../../shared/ui/icon';
import { LiveConnectionBanner } from '../../shared/ui/live-connection-banner';
import { PageAlert } from '../../shared/ui/page-alert';
import { changePhrase, changeSummary, deriveTile, summaryLine, TileContext, TileView } from './board';
import { LiveBoardStore } from './live-board-store';
import { RoomStatusTile, TileChange } from './room-status-tile';

/** Opt-in announcements: at most one summary per 30 s (board §10, accessibility A11Y-D2). */
export const ANNOUNCE_INTERVAL_MS = 30_000;
/** Reduced motion: static "Changed hh:mm:ss" for 10 s (board §4 row 9). */
export const CHANGE_MARK_MS = 10_000;
const SKELETON_DELAY_MS = 300;

/** "Announce changes" — off by default, kept for the session (board §10). */
@Injectable({ providedIn: 'root' })
export class LiveBoardPreferences {
  readonly announceChanges = signal(false);
}

interface Seen {
  readonly key: string;
  readonly sequence: number;
}

/**
 * Live status board (`/live`) — live-status-board.md v2 §1–§16, US-009 AC1–AC7, US-008-AC2/AC6 (display),
 * US-011 board reaction. Board mode (`?mode=board`, SHOULD — cut first) is not built.
 */
@Component({
  selector: 'app-live-status-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon, LiveConnectionBanner, RoomStatusTile],
  providers: [LiveBoardStore],
  host: { class: 'block sp-route-fade', '(focusin)': 'onFocusIn($event)' },
  template: `
    <div class="mx-auto max-w-7xl">
      <div class="flex flex-col gap-3 md:flex-row md:items-center md:justify-between">
        <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Live status</h1>
        <button
          type="button"
          [class]="toggleClasses()"
          [attr.aria-pressed]="prefs.announceChanges()"
          data-testid="announce-toggle"
          (click)="toggleAnnounce()"
        >
          @if (prefs.announceChanges()) {
            <app-icon name="check" />
          }
          Announce changes
        </button>
      </div>

      @if (store.loadState() === 'error') {
        <app-page-alert
          class="mt-4 block"
          message="Live status couldn't be loaded."
          actionLabel="Try again"
          [announceSeq]="store.errorAnnounceSeq()"
          [busy]="store.loading()"
          (action)="store.load('retry')"
        />
      } @else if (store.loadState() === 'loading') {
        <span class="sr-only">Loading live status…</span>
        <div class="mt-3" aria-hidden="true">
          @if (showSkeleton()) {
            <div class="sp-skeleton h-4 w-64 max-w-full"></div>
            <div class="sp-skeleton mt-3 h-4 w-96 max-w-full"></div>
          }
        </div>
        <h2 class="mt-6 text-xl font-semibold" id="rooms-heading">Rooms</h2>
        <ul
          aria-labelledby="rooms-heading"
          aria-busy="true"
          class="mt-3 grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4"
        >
          @if (showSkeleton()) {
            @for (i of skeletonTiles; track i) {
              <li aria-hidden="true" class="rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                <div class="sp-skeleton h-6 w-1/2"></div>
                <div class="sp-skeleton mt-3 h-4 w-1/3"></div>
                <div class="sp-skeleton mt-3 h-7 w-1/2"></div>
                <div class="sp-skeleton mt-3 h-4 w-2/3"></div>
                <div class="sp-skeleton mt-2 h-4 w-2/3"></div>
              </li>
            }
          }
        </ul>
      } @else {
        <p class="mt-2 flex items-center gap-2 text-sm text-text-muted" data-testid="live-status-line">
          @switch (statusLine().kind) {
            @case ('paused') {
              <app-icon name="wifi-off" />
            }
            @case ('live') {
              <span aria-hidden="true" class="inline-block size-2 rounded-full bg-success"></span>
            }
            @default {
              <span aria-hidden="true" class="inline-block size-2 rounded-full bg-text-muted"></span>
            }
          }
          <span class="tabular-nums">{{ statusLine().text }}</span>
        </p>

        @switch (store.banner()) {
          @case ('paused') {
            <app-live-connection-banner class="mt-3" variant="warning" [message]="pausedBannerText()" />
          }
          @case ('restored') {
            <app-live-connection-banner class="mt-3" variant="success" message="Live updates restored." />
          }
        }

        @if (store.resyncFailed()) {
          <app-page-alert
            class="mt-3 block"
            [message]="resyncText()"
            actionLabel="Try again"
            [announceSeq]="store.errorAnnounceSeq()"
            (action)="store.load('resync-retry')"
          />
        }

        <p class="mt-3 text-text tabular-nums" data-testid="live-summary">{{ summary() }}</p>

        <h2 class="mt-6 text-xl font-semibold" id="rooms-heading">Rooms ({{ tiles().length }})</h2>
        @if (tiles().length === 0) {
          <p class="mt-3 rounded-lg bg-surface p-6 text-text shadow-sm" data-testid="live-empty">
            No rooms configured yet.
          </p>
        } @else {
          <ul
            aria-labelledby="rooms-heading"
            class="mt-3 grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4"
            data-testid="room-tiles"
          >
            @for (tile of tiles(); track tile.roomId) {
              <li>
                <app-room-status-tile
                  [tile]="tile"
                  [change]="changes().get(tile.roomId) ?? null"
                  [reducedMotion]="reducedMotion()"
                />
              </li>
            }
          </ul>
        }
      }
    </div>
  `,
})
export class LiveStatusPage {
  protected readonly store = inject(LiveBoardStore);
  protected readonly prefs = inject(LiveBoardPreferences);
  private readonly hub = inject(LiveHub);
  private readonly timers = inject(TimersService);
  private readonly announcer = inject(Announcer);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);

  protected readonly skeletonTiles = [1, 2, 3, 4, 5, 6, 7];
  protected readonly showSkeleton = signal(false);
  protected readonly reducedMotion = signal(false);
  protected readonly changes = signal<ReadonlyMap<string, TileChange>>(new Map());

  private readonly context = computed<TileContext>(() => ({
    paused: this.store.paused(),
    serverNowMs: this.store.serverNowMs(),
    staleThresholdSeconds: this.timers.staleThresholdSeconds(),
    asOf: this.store.dataAsOf(),
  }));
  protected readonly tiles = computed<TileView[]>(() => {
    const ctx = this.context();
    return this.store.rooms().map((room) => deriveTile(room, ctx));
  });

  private readonly asOfText = computed(() => {
    const at = this.store.dataAsOf();
    return at ? formatOrgClockSeconds(at) : null;
  });

  protected readonly statusLine = computed<{ kind: 'paused' | 'live' | 'connecting'; text: string }>(() => {
    const asOf = this.asOfText();
    const suffix = asOf ? ` · data as of ${asOf}` : '';
    if (this.store.paused()) return { kind: 'paused', text: `Live updates paused${suffix}` };
    if (this.hub.everConnected()) return { kind: 'live', text: `Live${suffix}` };
    return { kind: 'connecting', text: 'Connecting to live updates…' };
  });

  protected readonly pausedBannerText = computed(() => {
    const asOf = this.asOfText();
    return `Live updates paused. Reconnecting…${asOf ? ` Showing data as of ${asOf}.` : ''}`;
  });

  protected readonly resyncText = computed(() => {
    const asOf = this.asOfText();
    return `Couldn't refresh live status.${asOf ? ` Showing data as of ${asOf}.` : ''}`;
  });

  protected readonly summary = computed(() => {
    if (this.store.paused()) {
      const asOf = this.asOfText();
      return `Live updates paused — counts as of ${asOf ?? '—'}`;
    }
    return summaryLine(this.tiles());
  });

  protected readonly toggleClasses = computed(
    () =>
      `${BTN_SECONDARY} min-h-11 w-full border-2 md:min-h-10 md:w-auto ` +
      (this.prefs.announceChanges() ? 'border-primary' : 'border-border-strong'),
  );

  private seen: Map<string, Seen> | null = null;
  private changeSeq = 0;
  private readonly changeTimers = new Map<string, ReturnType<typeof setTimeout>>();
  private readonly pendingPhrases = new Map<string, string>();
  private lastSummaryAt = Number.NEGATIVE_INFINITY;
  private summaryTimer: ReturnType<typeof setTimeout> | undefined;
  private resyncAlertFocused = false;

  constructor() {
    this.timers.ensureLoaded();
    const destroyRef = inject(DestroyRef);
    const skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);
    destroyRef.onDestroy(() => {
      clearTimeout(skeletonTimer);
      clearTimeout(this.summaryTimer);
      for (const timer of this.changeTimers.values()) clearTimeout(timer);
    });

    if (typeof window !== 'undefined' && typeof window.matchMedia === 'function') {
      const query = window.matchMedia('(prefers-reduced-motion: reduce)');
      this.reducedMotion.set(query.matches);
      const listener = (event: MediaQueryListEvent) => this.reducedMotion.set(event.matches);
      query.addEventListener?.('change', listener);
      destroyRef.onDestroy(() => query.removeEventListener?.('change', listener));
    }

    effect(() => {
      const tiles = this.tiles();
      const paused = this.store.paused();
      untracked(() => this.track(tiles, paused));
    });

    // UX-03 rule: if "Try again" of the resync alert had focus when the alert is removed, focus the h1.
    effect(() => {
      const failed = this.store.resyncFailed();
      untracked(() => {
        if (failed) return;
        if (!this.resyncAlertFocused) return;
        this.resyncAlertFocused = false;
        afterNextRender(() => this.focusHeadingIfLost(), { injector: this.injector });
      });
    });
  }

  protected onFocusIn(event: FocusEvent): void {
    const target = event.target;
    this.resyncAlertFocused =
      target instanceof Element && target.closest('app-page-alert') !== null && this.store.resyncFailed();
  }

  protected toggleAnnounce(): void {
    this.prefs.announceChanges.update((on) => !on);
    this.pendingPhrases.clear();
    clearTimeout(this.summaryTimer);
    this.summaryTimer = undefined;
  }

  /**
   * Headline changes (board §10): one-shot highlight (or static "Changed" text with reduced motion) and — when
   * "Announce changes" is on — a throttled summary. Only changes carried by new data (higher sequence) are
   * announced; clock-driven stale transitions only highlight. Pause / restore transitions are neither highlighted
   * nor announced (the paused / restored messages cover them).
   */
  private track(tiles: readonly TileView[], paused: boolean): void {
    if (paused) {
      this.seen = null;
      return;
    }
    const previous = this.seen;
    this.seen = new Map(tiles.map((t) => [t.roomId, { key: headlineKey(t), sequence: t.sequence }]));
    if (previous === null) return;
    for (const tile of tiles) {
      const before = previous.get(tile.roomId);
      if (!before || before.key === headlineKey(tile)) continue;
      this.markChanged(tile.roomId);
      if (tile.sequence !== before.sequence) this.queuePhrase(tile);
    }
  }

  private markChanged(roomId: string): void {
    const change: TileChange = { seq: ++this.changeSeq, at: formatOrgClockSeconds(new Date(this.store.serverNowMs())) };
    this.changes.update((current) => new Map(current).set(roomId, change));
    clearTimeout(this.changeTimers.get(roomId));
    this.changeTimers.set(
      roomId,
      setTimeout(() => {
        this.changeTimers.delete(roomId);
        this.changes.update((current) => {
          if (current.get(roomId)?.seq !== change.seq) return current;
          const next = new Map(current);
          next.delete(roomId);
          return next;
        });
      }, CHANGE_MARK_MS),
    );
  }

  private queuePhrase(tile: TileView): void {
    if (!this.prefs.announceChanges()) return;
    this.pendingPhrases.set(tile.roomId, changePhrase(tile));
    if (this.summaryTimer !== undefined) return;
    const wait = this.lastSummaryAt + ANNOUNCE_INTERVAL_MS - Date.now();
    if (wait <= 0) this.flushSummary();
    else this.summaryTimer = setTimeout(() => this.flushSummary(), wait);
  }

  private flushSummary(): void {
    this.summaryTimer = undefined;
    if (this.pendingPhrases.size === 0 || !this.prefs.announceChanges()) return;
    this.announcer.announce(changeSummary([...this.pendingPhrases.values()]));
    this.pendingPhrases.clear();
    this.lastSummaryAt = Date.now();
  }

  private focusHeadingIfLost(): void {
    const active = document.activeElement;
    if (active && active !== document.body && active !== document.documentElement) return;
    this.host.nativeElement.querySelector<HTMLElement>('h1')?.focus();
  }
}

function headlineKey(tile: TileView): string {
  return `${tile.headline.label}|${tile.headline.reason ?? ''}`;
}
