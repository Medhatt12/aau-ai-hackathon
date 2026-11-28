import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
} from '@angular/core';
import { ConnectionService } from '../core/connection/connection.service';
import { formatClock } from '../shared/time/format';
import { Icon } from '../shared/ui/icon';

/**
 * ApiConnectionBanner (spec "Components" / "Disconnected"). Lost states use `role="alert"`
 * (inserted once per outage); "Connection restored." is announced via the global polite region.
 * In normal flow under the sticky header, so it never covers the focused element.
 */
@Component({
  selector: 'app-connection-banner',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Icon],
  host: { '(focusin)': 'onFocusIn()', '(focusout)': 'onFocusOut($event)' },
  template: `
    @switch (connection.state()) {
      @case ('restored') {
        <div class="sp-banner-in border-b border-border bg-surface" data-testid="connection-banner">
          <div class="mx-auto flex max-w-7xl items-center gap-2 border-l-4 border-success px-4 py-2">
            <app-icon name="circle-check" [size]="20" class="text-success" />
            <p>Connection restored.</p>
          </div>
        </div>
      }
      @case ('hidden') {}
      @default {
        <div role="alert" class="sp-banner-in border-b border-border bg-surface" data-testid="connection-banner">
          <div class="mx-auto flex max-w-7xl flex-wrap items-center gap-x-3 gap-y-2 border-l-4 border-warning px-4 py-2">
            <app-icon name="cloud-off" [size]="20" class="text-warning" />
            <p class="flex-1">{{ message() }}</p>
            <button
              type="button"
              class="min-h-11 rounded-md border border-border-strong bg-surface px-4 font-medium text-text hover:bg-surface-muted"
              [attr.aria-busy]="connection.checking() || null"
              (click)="connection.retryNow()"
            >
              Retry now
            </button>
          </div>
        </div>
      }
    }
  `,
})
export class ConnectionBanner {
  protected readonly connection = inject(ConnectionService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly injector = inject(Injector);
  /** True while keyboard focus is (or was, until the element was removed) inside the banner. */
  private focusInside = false;

  constructor() {
    // UX-03: if the focused element (e.g. "Retry now") is removed with the banner, move focus to the
    // page h1 (or #main) — never leave it on <body>.
    effect(() => {
      this.connection.state();
      afterNextRender(() => this.restoreFocusIfLost(), { injector: this.injector });
    });
  }

  protected onFocusIn(): void {
    this.focusInside = true;
  }

  protected onFocusOut(event: Event): void {
    const next = event instanceof FocusEvent ? event.relatedTarget : null;
    if (next instanceof Node) {
      this.focusInside = this.host.nativeElement.contains(next);
      return;
    }
    // No related target: focus went nowhere. Stop tracking unless the focused element was removed
    // from the DOM (banner hidden) — that case is handled by restoreFocusIfLost().
    const target = event.target;
    queueMicrotask(() => {
      if (target instanceof Node && target.isConnected) this.focusInside = false;
    });
  }

  private restoreFocusIfLost(): void {
    if (!this.focusInside) return;
    const active = document.activeElement;
    if (active && active !== document.body && active !== document.documentElement) {
      this.focusInside = this.host.nativeElement.contains(active);
      return;
    }
    this.focusInside = false;
    const target = document.querySelector<HTMLElement>('main h1') ?? document.getElementById('main');
    if (!target) return;
    if (!target.hasAttribute('tabindex')) target.setAttribute('tabindex', '-1');
    target.focus();
  }

  protected readonly message = computed(() => {
    const at = this.connection.lastDataAt();
    const dataSentence = at ? ` Data shown is from ${formatClock(at)}.` : '';
    return this.connection.state() === 'offline'
      ? `You're offline.${dataSentence}`
      : `Can't reach SpacePulse. Retrying…${dataSentence}`;
  });
}
