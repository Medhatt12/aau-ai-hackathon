import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subscription } from 'rxjs';
import { Room } from '../../contracts/rest-spacepulse-api-v1';
import { PageHeading } from '../../core/a11y/page-heading';
import { asApiError } from '../../core/http/api-error';
import { SpacePulseApi } from '../../core/spacepulse-api';
import { Icon } from '../../shared/ui/icon';
import { PageAlert } from '../../shared/ui/page-alert';

export const SKELETON_DELAY_MS = 300;

/** "display" → "Display", "video-conference" → "Video conference". */
export function equipmentLabel(value: string): string {
  const text = value.replace(/[-_]+/g, ' ').trim();
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** Read-only room overview (US-002-AC1, ITER-00). No status, no "Free". */
@Component({
  selector: 'app-rooms-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [PageHeading, PageAlert, Icon],
  host: { class: 'block sp-route-fade' },
  template: `
    <h1 #heading appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Rooms</h1>
    @if (rooms(); as list) {
      <p class="mt-1 text-text-muted" data-testid="rooms-count">
        {{ list.length }} {{ list.length === 1 ? 'room' : 'rooms' }}
      </p>
    }

    <div class="mt-6" [attr.aria-busy]="loading() || null">
      @if (error(); as message) {
        <app-page-alert
          class="mb-4 block"
          [message]="message"
          [actionLabel]="retryable() ? 'Try again' : null"
          [announceSeq]="errorAnnounceSeq()"
          [busy]="loading()"
          (action)="retry()"
        />
      }

      @if (loading() && !rooms()) {
        <span class="sr-only">Loading rooms…</span>
        @if (showSkeleton()) {
          <ul class="grid gap-4 md:grid-cols-2 xl:grid-cols-3" aria-hidden="true">
            @for (i of skeletonItems; track i) {
              <li class="rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                <div class="sp-skeleton h-6 w-1/2"></div>
                <div class="sp-skeleton mt-3 h-4 w-1/3"></div>
                <div class="sp-skeleton mt-2 h-4 w-2/3"></div>
              </li>
            }
          </ul>
        }
      }

      @if (rooms(); as list) {
        @if (list.length === 0) {
          <p class="rounded-lg bg-surface p-6 text-text-muted shadow-sm">No rooms available yet.</p>
        } @else {
          <ul class="grid gap-4 md:grid-cols-2 xl:grid-cols-3" data-testid="room-list">
            @for (room of list; track room.roomId) {
              <li>
                <article class="h-full rounded-lg bg-surface p-4 shadow-sm lg:p-6">
                  <h2 class="text-lg font-medium text-text">{{ room.name }}</h2>
                  <p class="mt-2 flex items-center gap-2 text-sm text-text-muted">
                    <app-icon name="users" />Capacity {{ room.capacity }}
                  </p>
                  <p class="mt-1 text-sm text-text-muted">{{ equipmentText(room) }}</p>
                </article>
              </li>
            }
          </ul>
        }
      }
    </div>
  `,
})
export class RoomsPage {
  private readonly api = inject(SpacePulseApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly heading = viewChild.required<ElementRef<HTMLElement>>('heading');

  protected readonly rooms = signal<readonly Room[] | null>(null);
  protected readonly loading = signal(false);
  protected readonly showSkeleton = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly retryable = signal(true);
  /** Non-null only when the current error came from a user "Try again" (UX-04). */
  protected readonly errorAnnounceSeq = signal<number | null>(null);
  private announceCounter = 0;
  protected readonly skeletonItems = [1, 2, 3];

  private request: Subscription | undefined;
  private skeletonTimer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    this.destroyRef.onDestroy(() => clearTimeout(this.skeletonTimer));
    this.load(false);
  }

  protected retry(): void {
    this.load(true);
  }

  protected equipmentText(room: Room): string {
    return room.equipment.length === 0 ? 'No equipment listed' : room.equipment.map(equipmentLabel).join(' · ');
  }

  private load(userInitiated: boolean): void {
    this.request?.unsubscribe();
    this.loading.set(true);
    this.showSkeleton.set(false);
    clearTimeout(this.skeletonTimer);
    this.skeletonTimer = setTimeout(() => this.showSkeleton.set(true), SKELETON_DELAY_MS);

    this.request = this.api
      .getRooms()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (rooms) => {
          clearTimeout(this.skeletonTimer);
          this.rooms.set(rooms);
          this.error.set(null);
          this.errorAnnounceSeq.set(null);
          this.loading.set(false);
          if (userInitiated) this.heading().nativeElement.focus();
        },
        error: (err: unknown) => {
          clearTimeout(this.skeletonTimer);
          this.loading.set(false);
          const apiError = asApiError(err);
          if (apiError.kind === 'unauthorized') return; // interceptor navigates to sign-in
          const rateLimited = apiError.kind === 'rate-limited';
          this.error.set(rateLimited ? 'Too many requests. Try again in a moment.' : "Rooms couldn't be loaded.");
          this.retryable.set(!rateLimited);
          this.errorAnnounceSeq.set(userInitiated ? ++this.announceCounter : null);
        },
      });
  }
}
