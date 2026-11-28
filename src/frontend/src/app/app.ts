import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Announcer } from './core/a11y/announcer';

@Component({
  selector: 'app-root',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterOutlet],
  template: `
    <router-outlet />
    <div class="sr-only" aria-live="polite" aria-atomic="true" data-testid="announcer">{{ announcer.message() }}</div>
  `,
})
export class App {
  protected readonly announcer = inject(Announcer);
}
