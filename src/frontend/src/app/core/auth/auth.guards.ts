import { inject } from '@angular/core';
import { CanActivateFn, CanMatchFn, RedirectCommand, Router, UrlSegment } from '@angular/router';
import { Role } from '../../contracts/rest-spacepulse-api-v1';
import { AuthService } from './auth.service';

/**
 * Session guard (canMatch on the app-shell route, evaluated on every navigation — so Back after
 * sign-out re-checks). Restores the session once via A3; without session → `/sign-in?returnUrl=…`.
 * Runs before child matching, so role-based child matching sees the restored user.
 */
export const authGuard: CanMatchFn = async (_route, segments: UrlSegment[]) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const user = await auth.ensureSession();
  if (user) return true;
  const attempted =
    router.currentNavigation()?.extractedUrl.toString() ??
    `/${segments.map((s) => s.path).join('/')}`;
  const queryParams = attempted === '/' || attempted === '' ? {} : { returnUrl: attempted };
  return new RedirectCommand(router.createUrlTree(['/sign-in'], { queryParams }));
};

/** `/sign-in` guard: a signed-in user is sent to `/rooms`. */
export const signedOutGuard: CanActivateFn = async () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const user = await auth.ensureSession();
  return user ? new RedirectCommand(router.parseUrl('/rooms')) : true;
};

/**
 * Role match: selects the route variant for the current role. Users without the role fall through
 * to the Not permitted variant of the same path (rendered in place, no redirect).
 */
export function roleMatch(role: Role): CanMatchFn {
  return () => inject(AuthService).user()?.role === role;
}
