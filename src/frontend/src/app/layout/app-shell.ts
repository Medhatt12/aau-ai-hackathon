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
import { LiveHub } from '../core/realtime/live-hub';
import { TimersService } from '../core/settings/timers.service';
import { SimulationIndicator } from '../core/simulation/simulation-indicator';
import { SimulationPill } from '../shared/ui/evidence-badge';
import { Icon } from '../shared/ui/icon';
import { ConnectionBanner } from './connection-banner';

/** CSS custom property read by `html { scroll-padding-top }` in styles.css. */
export const STICKY_OFFSET_VAR = '--sp-sticky-offset';

const NAV_LINK =
  'inline-flex min-h-12 items-center border-b-2 border-transparent px-1 font-medium whitespace-nowrap text-text hover:border-border-strong aria-[current=page]:border-primary xl:min-h-16';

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
        <div class="mx-auto flex max-w-7xl flex-wrap items-center gap-x-3 px-4 sm:gap-x-6 xl:flex-nowrap">
          <a
            routerLink="/rooms"
            class="order-1 inline-flex min-h-14 shrink-0 items-center text-xl font-semibold text-text max-[359px]:text-lg xl:min-h-16"
            >SpacePulse</a
          >
          <!-- Row 2 below xl (shell v1.5): nav only (v1.3 / UX-08: the simulation pill moved into <main> below sm). -->
          <div
            class="order-3 flex w-full min-w-0 items-center border-t border-border xl:order-2 xl:w-auto xl:border-t-0"
            data-testid="nav-row"
          >
            <!-- Employee: Rooms · My bookings ("Bookings" < 400 px) · Live fit one line. FacilityManager (shell v1.5,
                 UX-SH-20): + Devices · Sustainability; the list may wrap to a 2nd line below ≈ 600 px, each link
                 stays whitespace-nowrap (never truncated). -->
            <nav aria-label="Main" class="min-w-0">
              <ul class="flex flex-wrap gap-x-6 gap-y-0 max-[359px]:gap-x-4" data-testid="nav-list">
                <li>
                  <a routerLink="/rooms" routerLinkActive="is-active" ariaCurrentWhenActive="page" [class]="navLink"
                    >Rooms</a
                  >
                </li>
                <li>
                  <!-- display:none on the inactive span keeps accessible name = visible text (2.5.3).
                       Both spans MUST share the same 400 px boundary: Tailwind 4 max-[400px] = (width < 400px),
                       min-[400px] = (width >= 400px) → exactly one label at every width (DEF-ITER04-01). -->
                  <a routerLink="/bookings" routerLinkActive="is-active" ariaCurrentWhenActive="page" [class]="navLink"
                    ><span class="max-[400px]:hidden" data-testid="nav-bookings-long">My bookings</span
                    ><span class="min-[400px]:hidden" data-testid="nav-bookings-short">Bookings</span></a
                  >
                </li>
                <li>
                  <a routerLink="/live" routerLinkActive="is-active" ariaCurrentWhenActive="page" [class]="navLink"
                    >Live</a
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
                  <li>
                    <a
                      routerLink="/sustainability"
                      routerLinkActive="is-active"
                      ariaCurrentWhenActive="page"
                      [class]="navLink"
                      >Sustainability</a
                    >
                  </li>
                }
              </ul>
            </nav>
          </div>
          <!-- flex-1 + basis-0: this cluster shrinks instead of wrapping to its own row. -->
          <div class="order-2 flex min-w-0 flex-1 basis-0 items-center justify-end gap-3 xl:order-3">
            @if (simulation.active()) {
              <span class="hidden shrink-0 sm:inline-flex" data-testid="simulation-pill-wide"
                ><app-simulation-pill
              /></span>
            }
            @if (auth.user(); as user) {
              <!-- UX-08: the role is never truncated; the name truncates first; below 360 px the role may wrap. -->
              <p class="flex min-w-0 flex-col text-sm sm:flex-row sm:gap-1" data-testid="user-block">
                <span class="min-w-0 truncate font-semibold text-text">{{ user.displayName }}</span
                ><span class="sr-only">, </span><span aria-hidden="true" class="hidden sm:inline">·</span>
                <span class="shrink-0 whitespace-nowrap text-text-muted max-[359px]:whitespace-normal">{{
                  auth.roleLabel()
                }}</span>
              </p>
            }
            <button
              type="button"
              class="inline-flex min-h-11 min-w-11 shrink-0 items-center justify-center gap-2 rounded-md font-medium whitespace-nowrap text-text hover:bg-surface-muted sm:min-h-10 sm:px-3"
              [attr.aria-busy]="signingOut() || null"
              (click)="signOut()"
            >
              <app-icon name="log-out" [size]="20" />
              <span class="max-sm:sr-only" data-testid="sign-out-label">{{
                signingOut() ? 'Signing out…' : 'Sign out'
              }}</span>
            </button>
          </div>
        </div>
      </header>
      <app-connection-banner />
    </div>
    <main #main id="main" tabindex="-1" class="mx-auto max-w-7xl px-4 py-6 lg:py-8">
      @if (simulation.active()) {
        <!-- Below sm the SimulationPill sits in a right-aligned strip at the top of main (v1.3 §2.1). -->
        <div class="mb-2 flex justify-end sm:hidden" data-testid="simulation-pill-narrow">
          <app-simulation-pill />
        </div>
      }
      <router-outlet />
    </main>
  `,
})
export class AppShell {
  protected readonly auth = inject(AuthService);
  protected readonly simulation = inject(SimulationIndicator);
  private readonly hub = inject(LiveHub);
  protected readonly signingOut = signal(false);
  protected readonly navLink = NAV_LINK;
  private readonly main = viewChild.required<ElementRef<HTMLElement>>('main');
  private readonly sticky = viewChild.required<ElementRef<HTMLElement>>('sticky');

  constructor() {
    // One app-wide hub connection while signed in (board §8); S1 supplies the org time zone (design §10).
    // The shell is destroyed on sign-out and on the 401 flow, which stops the hub.
    inject(TimersService).ensureLoaded();
    this.hub.start();
    const destroyRef = inject(DestroyRef);
    destroyRef.onDestroy(() => this.hub.stop());
    // UX-02: html `scroll-padding-top` follows the real sticky header + connection banner height
    // (styles.css reads --sp-sticky-offset), so focused elements are never covered (WCAG 2.4.11).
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
    this.hub.stop(); // sign-out stops the hub connection (design §6.1/§10)
    try {
      await this.auth.logout();
    } finally {
      this.signingOut.set(false);
    }
  }
}
