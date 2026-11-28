import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageHeading } from '../../core/a11y/page-heading';
import { AuthService } from '../../core/auth/auth.service';

const LINK =
  'inline-flex min-h-11 items-center font-medium text-primary underline underline-offset-4 hover:text-primary-hover';

/** Not permitted view, rendered in place on role-restricted URLs (spec "403"). */
@Component({
  selector: 'app-not-permitted',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, PageHeading],
  host: { class: 'block sp-route-fade' },
  template: `
    <section class="mx-auto max-w-xl rounded-lg bg-surface p-6 text-center shadow-sm" data-testid="not-permitted">
      <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Not permitted</h1>
      <p class="mt-2 text-text-muted">
        Facility manager access needed. You're signed in as {{ auth.user()?.displayName }} ({{ auth.roleLabel() }}).
      </p>
      <a routerLink="/rooms" [class]="link">Go to rooms</a>
    </section>
  `,
})
export class NotPermitted {
  protected readonly auth = inject(AuthService);
  protected readonly link = LINK;
}

@Component({
  selector: 'app-not-found',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, PageHeading],
  host: { class: 'block sp-route-fade' },
  template: `
    <section class="mx-auto max-w-xl rounded-lg bg-surface p-6 text-center shadow-sm">
      <h1 appPageHeading class="text-2xl font-semibold lg:text-3xl lg:font-bold">Page not found</h1>
      <a routerLink="/rooms" [class]="link">Go to rooms</a>
    </section>
  `,
})
export class NotFound {
  protected readonly link = LINK;
}
