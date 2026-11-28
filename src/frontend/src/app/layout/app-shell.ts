import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth/auth.service';
import { SimulationIndicator } from '../core/simulation/simulation-indicator';
import { SimulationPill } from '../shared/ui/evidence-badge';
import { Icon } from '../shared/ui/icon';
import { ConnectionBanner } from './connection-banner';

/** CSS custom property read by `html { scroll-padding-top }` in styles.css. */
export const STICKY_OFFSET_VAR = '--sp-sticky-offset';

const NAV_LINK =
  'inline-flex min-h-12 items-center border-b-2 border-transparent px-1 font-medium text-text hover:border-border-strong aria-[current=page]:border-primary lg:min-h-16';

/** Signed-in app shell: skip link, AppHeader (full), ApiConnectionBanner slot, main. */
@Component({
  selector: 'app-shell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ConnectionBanner, SimulationPill, Icon],
  template: `
    <a
      href="#main"
      class="sr-only z-50 rounded-md bg-primary px-4 py-3 font-medium text-on-primary focus:not-sr-only focus:fixed focus:top-2 focus:left-2"
      (click)="skipToMain($event)"
      >Skip to main content</a
    >
    <div #sticky class="sticky top-0 z-30">
      <header class="border-b border-border bg-surface">
        <div class="mx-auto flex max-w-7xl flex-wrap items-center gap-x-3 px-4 sm:gap-x-6 lg:flex-nowrap">
          <a
            routerLink="/rooms"
            class="order-1 inline-flex min-h-14 shrink-0 items-center text-xl font-semibold text-text lg:min-h-16"
            >SpacePulse</a
          >
          <!-- Row 2 below lg. Below sm the simulation pill lives here (right-aligned) so the header stays ≤ 2 rows. -->
          <div
            class="order-3 flex w-full min-w-0 items-center gap-3 border-t border-border max-[359px]:gap-2 lg:order-2 lg:w-auto lg:border-t-0"
            data-testid="nav-row"
          >
            <!-- DEF-004: nav + compact pill must fit 288 px (320 px viewport − px-4) on one row. -->
            <nav aria-label="Main" class="min-w-0">
              <ul class="flex gap-6 max-[359px]:gap-4" data-testid="nav-list">
                <li>
                  <a routerLink="/rooms" routerLinkActive="is-active" ariaCurrentWhenActive="page" [class]="navLink"
                    >Rooms</a
                  >
                </li>
                @if (auth.isFacilityManager()) {
                  <li>
                    <a
                      routerLink="/admin/devices"
                      routerLinkActive="is-active"
                      ariaCurrentWhenActive="page"
                      [class]="navLink"
                      >Devices</a
                    >
                  </li>
                }
              </ul>
            </nav>
            @if (simulation.active()) {
              <span class="ml-auto shrink-0 sm:hidden" data-testid="simulation-pill-narrow"><app-simulation-pill /></span>
            }
          </div>
          <!-- flex-1 + basis-0: this cluster shrinks instead of wrapping to its own row. -->
          <div class="order-2 flex min-w-0 flex-1 basis-0 items-center justify-end gap-3 lg:order-3">
            @if (simulation.active()) {
              <span class="hidden shrink-0 sm:inline-flex" data-testid="simulation-pill-wide"
                ><app-simulation-pill
              /></span>
            }
            @if (auth.user(); as user) {
              <p class="flex min-w-0 flex-col text-sm sm:flex-row sm:gap-1" data-testid="user-block">
                <span class="truncate font-semibold text-text">{{ user.displayName }}</span
                ><span class="sr-only">, </span><span aria-hidden="true" class="hidden sm:inline">·</span>
                <span class="truncate text-text-muted">{{ auth.roleLabel() }}</span>
              </p>
            }
            <button
              type="button"
              class="inline-flex min-h-11 min-w-11 shrink-0 items-center justify-center gap-2 rounded-md px-3 font-medium whitespace-nowrap text-text hover:bg-surface-muted sm:min-h-10"
              [attr.aria-busy]="signingOut() || null"
              (click)="signOut()"
            >
              <app-icon name="log-out" [size]="20" />
              <span class="max-[359px]:sr-only">{{ signingOut() ? 'Signing out…' : 'Sign out' }}</span>
            </button>
          </div>
        </div>
      </header>
      <app-connection-banner />
    </div>
    <main #main id="main" tabindex="-1" class="mx-auto max-w-7xl px-4 py-6 lg:py-8">
      <router-outlet />
    </main>
  `,
})
export class AppShell {
  protected readonly auth = inject(AuthService);
  protected readonly simulation = inject(SimulationIndicator);
  protected readonly signingOut = signal(false);
  protected readonly navLink = NAV_LINK;
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');
  private readonly sticky = viewChild.required<ElementRef<HTMLElement>>('sticky');

  constructor() {
    // UX-02: html `scroll-padding-top` follows the real sticky header + connection banner height
    // (styles.css reads --sp-sticky-offset), so focused elements are never covered (WCAG 2.4.11).
    const destroyRef = inject(DestroyRef);
    afterNextRender(() => {
      if (typeof ResizeObserver === 'undefined') return;
      const root = document.documentElement;
      const el = this.sticky().nativeElement;
      const update = () => root.style.setProperty(STICKY_OFFSET_VAR, `${Math.ceil(el.getBoundingClientRect().height)}px`);
      const observer = new ResizeObserver(update);
      observer.observe(el);
      update();
      destroyRef.onDestroy(() => {
        observer.disconnect();
        root.style.removeProperty(STICKY_OFFSET_VAR);
      });
    });
  }

  protected skipToMain(event: Event): void {
    event.preventDefault();
    this.main().nativeElement.focus();
  }

  protected async signOut(): Promise<void> {
    if (this.signingOut()) return;
    this.signingOut.set(true);
    try {
      await this.auth.logout();
    } finally {
      this.signingOut.set(false);
    }
  }
}
