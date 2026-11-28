import { Injectable, signal } from '@angular/core';

/**
 * Single global polite live region (accessibility spec "Announcements").
 * The region itself is rendered once by the root `App` component.
 */
@Injectable({ providedIn: 'root' })
export class Announcer {
  private readonly messageState = signal('');
  readonly message = this.messageState.asReadonly();
  private timer: ReturnType<typeof setTimeout> | undefined;

  announce(text: string): void {
    // Clear first so that repeating the same text is announced again.
    this.messageState.set('');
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.messageState.set(text), 50);
  }
}
