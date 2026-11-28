import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiPaths, LoginRequest, Me, Role } from '../../contracts/rest-spacepulse-api-v1';
import { asApiError } from '../http/api-error';

export type SignInNotice = 'signed-out' | 'session-ended';

export type LoginResult =
  | { readonly kind: 'success'; readonly user: Me }
  | { readonly kind: 'invalid' }
  | { readonly kind: 'rate-limited'; readonly retryAfterSeconds: number | null }
  | { readonly kind: 'network' }
  | { readonly kind: 'server' };

/** Human-readable role labels (spec UserBlock). */
export const ROLE_LABELS: Readonly<Record<Role, string>> = {
  Employee: 'Employee',
  FacilityManager: 'Facility manager',
};

/** Routes that require a specific role. Used for returnUrl validation and the role check. */
const ROLE_RESTRICTED_PREFIXES: readonly { readonly prefix: string; readonly role: Role }[] = [
  { prefix: '/admin', role: 'FacilityManager' },
];

/**
 * Client-side session state for the cookie-based demo authentication (ADR-0007).
 * The backend is authoritative; this only drives navigation and display.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly userState = signal<Me | null>(null);
  private readonly noticeState = signal<SignInNotice | null>(null);
  private restored = false;
  private restoring: Promise<Me | null> | null = null;

  readonly user = this.userState.asReadonly();
  readonly isSignedIn = computed(() => this.userState() !== null);
  readonly isFacilityManager = computed(() => this.userState()?.role === 'FacilityManager');
  readonly roleLabel = computed(() => {
    const user = this.userState();
    return user ? ROLE_LABELS[user.role] : '';
  });

  /** Restores the session once via A3 `GET /auth/me`; later calls use the cached state. */
  ensureSession(): Promise<Me | null> {
    if (this.restored) return Promise.resolve(this.userState());
    this.restoring ??= firstValueFrom(this.http.get<Me>(ApiPaths.me)).then(
      (user) => {
        this.userState.set(user);
        this.restored = true;
        this.restoring = null;
        return user;
      },
      (error: unknown) => {
        const apiError = asApiError(error);
        // 401/403 = definitively no session. Network/5xx: stay unrestored so a later navigation retries.
        if (apiError.kind === 'unauthorized' || apiError.kind === 'forbidden') this.restored = true;
        this.restoring = null;
        return null;
      },
    );
    return this.restoring;
  }

  /** A1 `POST /auth/login`. Credentials are never logged or stored. */
  async login(request: LoginRequest): Promise<LoginResult> {
    try {
      const user = await firstValueFrom(this.http.post<Me>(ApiPaths.login, request));
      this.userState.set(user);
      this.restored = true;
      this.noticeState.set(null);
      return { kind: 'success', user };
    } catch (error: unknown) {
      const apiError = asApiError(error);
      switch (apiError.kind) {
        // Only 401 (`auth.invalid-credentials`) means wrong credentials.
        case 'unauthorized':
          return { kind: 'invalid' };
        case 'rate-limited':
          return { kind: 'rate-limited', retryAfterSeconds: apiError.retryAfterSeconds };
        case 'network':
          return { kind: 'network' };
        // 403 (e.g. `request.origin-invalid`), 415, other 4xx and 5xx → generic "unavailable" copy.
        case 'forbidden':
        case 'client':
        case 'server':
          return { kind: 'server' };
      }
    }
  }

  /** A2 `POST /auth/logout`; client state is cleared regardless of the API result. */
  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post<void>(ApiPaths.logout, {}));
    } catch {
      // Ignored by design (spec: "regardless of API result clear client state").
    }
    this.clear();
    this.noticeState.set('signed-out');
    await this.router.navigateByUrl('/sign-in');
  }

  /** Called by the HTTP interceptor for any 401 outside sign-in/restore. */
  handleUnauthorized(): void {
    const hadSession = this.userState() !== null;
    this.clear();
    if (hadSession) this.noticeState.set('session-ended');
    const current = this.router.url;
    if (current.startsWith('/sign-in')) return;
    void this.router.navigate(['/sign-in'], { queryParams: { returnUrl: current } });
  }

  /** Returns and clears the pending sign-in page notice. */
  consumeNotice(): SignInNotice | null {
    const notice = this.noticeState();
    this.noticeState.set(null);
    return notice;
  }

  canOpen(url: string, role: Role | null): boolean {
    const restriction = ROLE_RESTRICTED_PREFIXES.find(
      (r) => url === r.prefix || url.startsWith(`${r.prefix}/`),
    );
    return restriction === undefined || restriction.role === role;
  }

  /** Internal, role-permitted path or `/rooms` (spec: returnUrl handling). */
  safeReturnUrl(raw: string | null | undefined, role: Role | null): string {
    if (!raw || !raw.startsWith('/') || raw.startsWith('//') || raw.startsWith('/\\')) return '/rooms';
    if (raw.startsWith('/sign-in')) return '/rooms';
    return this.canOpen(raw, role) ? raw : '/rooms';
  }

  private clear(): void {
    this.userState.set(null);
    this.restored = true;
    this.restoring = null;
  }
}
