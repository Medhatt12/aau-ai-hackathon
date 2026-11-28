import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Announcer } from '../../core/a11y/announcer';
import { AuthService, LoginResult, SignInNotice } from '../../core/auth/auth.service';
import { ConnectionBanner } from '../../layout/connection-banner';
import { formatClock } from '../../shared/time/format';
import { Icon } from '../../shared/ui/icon';

type FieldName = 'email' | 'password';
type FieldErrors = Partial<Record<FieldName, string>>;

export const SIGN_IN_COPY = {
  invalid: 'Invalid sign-in',
  rateLimitedNoHeader: 'Too many sign-in attempts. Try again in a minute.',
  network: "SpacePulse can't be reached. Check your connection and try again.",
  server: 'Sign-in is unavailable right now. Try again in a moment.',
  emptyEmail: 'Enter your email',
  emptyPassword: 'Enter your password',
} as const;

const NOTICE_COPY: Readonly<Record<SignInNotice, string>> = {
  'signed-out': 'You have signed out.',
  'session-ended': 'Your session has ended. Sign in again to continue.',
};

export function loginFailureMessage(result: Exclude<LoginResult, { kind: 'success' }>, now: Date): string {
  switch (result.kind) {
    case 'invalid':
      return SIGN_IN_COPY.invalid;
    case 'rate-limited':
      return result.retryAfterSeconds === null
        ? SIGN_IN_COPY.rateLimitedNoHeader
        : `Too many sign-in attempts. Try again after ${formatClock(new Date(now.getTime() + result.retryAfterSeconds * 1000))}.`;
    case 'network':
      return SIGN_IN_COPY.network;
    case 'server':
      return SIGN_IN_COPY.server;
  }
}

const INPUT =
  'block h-11 w-full rounded-md border border-border-strong bg-surface px-3 text-base text-text aria-[invalid=true]:border-2 aria-[invalid=true]:border-danger';

@Component({
  selector: 'app-sign-in-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ReactiveFormsModule, ConnectionBanner, Icon],
  template: `
    <header class="border-b border-border bg-surface">
      <div class="mx-auto flex min-h-14 max-w-7xl items-center px-4 lg:min-h-16">
        <span class="text-xl font-semibold text-text">SpacePulse</span>
      </div>
    </header>
    <app-connection-banner />
    <main class="px-4 py-8 sm:py-16">
      <div class="mx-auto w-full max-w-[400px] rounded-lg bg-surface p-4 shadow-sm sm:p-6">
        <h1 class="text-2xl font-semibold">Sign in to SpacePulse</h1>
        <p class="mt-1 text-text-muted">Use your demo account.</p>

        @if (notice(); as text) {
          <div class="mt-4 flex gap-2 rounded-md border-l-4 border-info bg-surface p-3" data-testid="sign-in-notice">
            <app-icon name="info" [size]="20" class="text-info" />
            <p>{{ text }}</p>
          </div>
        }

        @if (showSummary()) {
          <div
            #summary
            tabindex="-1"
            role="group"
            aria-labelledby="error-summary-heading"
            [attr.aria-describedby]="summaryMessage() !== null ? 'error-summary-message' : 'error-summary-list'"
            class="mt-4 flex gap-2 rounded-md border-l-4 border-danger bg-surface p-3"
            data-testid="error-summary"
          >
            <app-icon name="circle-alert" [size]="20" class="text-danger" />
            <div>
              <h2 id="error-summary-heading" class="font-semibold">There is a problem</h2>
              @if (summaryMessage(); as message) {
                <p id="error-summary-message" data-testid="error-summary-message">{{ message }}</p>
              } @else {
                <ul id="error-summary-list">
                  @if (fieldErrors().email; as msg) {
                    <li>
                      <a href="#email" class="text-primary underline" (click)="focusField($event, 'email')">{{ msg }}</a>
                    </li>
                  }
                  @if (fieldErrors().password; as msg) {
                    <li>
                      <a href="#password" class="text-primary underline" (click)="focusField($event, 'password')">{{
                        msg
                      }}</a>
                    </li>
                  }
                </ul>
              }
            </div>
          </div>
        }

        <form novalidate class="mt-6 space-y-4" [formGroup]="form" (ngSubmit)="submit()">
          <div>
            <label for="email" class="font-medium">Email</label>
            <input
              #email
              id="email"
              type="email"
              autocomplete="username"
              formControlName="email"
              [class]="inputClass + ' mt-1'"
              [attr.aria-invalid]="fieldErrors().email ? 'true' : null"
              [attr.aria-describedby]="fieldErrors().email ? 'email-error' : null"
            />
            @if (fieldErrors().email; as msg) {
              <p id="email-error" class="mt-1 flex items-center gap-1 text-danger">
                <app-icon name="circle-alert" />{{ msg }}
              </p>
            }
          </div>

          <div>
            <label for="password" class="font-medium">Password</label>
            <div class="mt-1 flex gap-2">
              <input
                #password
                id="password"
                autocomplete="current-password"
                formControlName="password"
                [type]="showPassword() ? 'text' : 'password'"
                [class]="inputClass"
                [attr.aria-invalid]="fieldErrors().password ? 'true' : null"
                [attr.aria-describedby]="fieldErrors().password ? 'password-error' : null"
              />
              <button
                type="button"
                class="h-11 min-w-16 rounded-md border border-border-strong bg-surface px-3 font-medium text-text hover:bg-surface-muted"
                data-testid="password-toggle"
                (click)="showPassword.set(!showPassword())"
              >
                {{ showPassword() ? 'Hide' : 'Show' }}<span class="sr-only"> password</span>
              </button>
            </div>
            @if (fieldErrors().password; as msg) {
              <p id="password-error" class="mt-1 flex items-center gap-1 text-danger">
                <app-icon name="circle-alert" />{{ msg }}
              </p>
            }
          </div>

          <button
            type="submit"
            class="h-12 w-full rounded-md bg-primary px-4 font-medium text-on-primary hover:bg-primary-hover"
            [attr.aria-busy]="pending() || null"
          >
            {{ pending() ? 'Signing in…' : 'Sign in' }}
          </button>
        </form>
      </div>
    </main>
  `,
})
export class SignInPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly injector = inject(Injector);
  private readonly announcer = inject(Announcer);

  private readonly summary = viewChild<ElementRef<HTMLElement>>('summary');
  private readonly emailInput = viewChild.required<ElementRef<HTMLInputElement>>('email');
  private readonly passwordInput = viewChild.required<ElementRef<HTMLInputElement>>('password');

  protected readonly inputClass = INPUT;
  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true }),
    password: new FormControl('', { nonNullable: true }),
  });

  protected readonly pending = signal(false);
  protected readonly showPassword = signal(false);
  protected readonly notice = signal<string | null>(null);
  protected readonly fieldErrors = signal<FieldErrors>({});
  protected readonly summaryMessage = signal<string | null>(null);
  protected readonly showSummary = computed(
    () => this.summaryMessage() !== null || Object.keys(this.fieldErrors()).length > 0,
  );

  constructor() {
    const notice = this.auth.consumeNotice();
    if (notice) {
      this.notice.set(NOTICE_COPY[notice]);
      this.announcer.announce(NOTICE_COPY[notice]);
    }
    afterNextRender(() => this.emailInput().nativeElement.focus());
  }

  protected focusField(event: Event, field: FieldName): void {
    event.preventDefault();
    (field === 'email' ? this.emailInput() : this.passwordInput()).nativeElement.focus();
  }

  protected async submit(): Promise<void> {
    if (this.pending()) return; // double submit blocked
    this.notice.set(null);
    const { email, password } = this.form.getRawValue();

    const errors: FieldErrors = {};
    if (email.trim() === '') errors.email = SIGN_IN_COPY.emptyEmail;
    if (password === '') errors.password = SIGN_IN_COPY.emptyPassword;
    if (Object.keys(errors).length > 0) {
      this.showError(errors, null);
      return;
    }

    this.fieldErrors.set({});
    this.pending.set(true);
    const result = await this.auth.login({ email: email.trim(), password });
    this.pending.set(false);

    if (result.kind === 'success') {
      const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
      await this.router.navigateByUrl(this.auth.safeReturnUrl(returnUrl, result.user.role));
      return;
    }
    // Credential/429/network errors: summary only, no field marked invalid, inputs kept (US-002-AC2).
    this.showError({}, loginFailureMessage(result, new Date()));
  }

  private showError(errors: FieldErrors, message: string | null): void {
    this.fieldErrors.set(errors);
    this.summaryMessage.set(message);
    afterNextRender(() => this.summary()?.nativeElement.focus(), { injector: this.injector });
  }
}
