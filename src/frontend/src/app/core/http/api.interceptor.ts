import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, tap, throwError } from 'rxjs';
import { API_BASE, ApiPaths } from '../../contracts/rest-spacepulse-api-v1';
import { AuthService } from '../auth/auth.service';
import { ConnectionService } from '../connection/connection.service';
import { ApiError, isReachabilityFailure } from './api-error';

/** Endpoints whose 401 is handled by the caller, not by the global redirect. */
const UNAUTHORIZED_EXEMPT: readonly string[] = [ApiPaths.login, ApiPaths.me, ApiPaths.logout];

/**
 * Marks a session probe (e.g. LiveHub's `GET /auth/me` after failed hub connects): its 401 is NOT exempt and runs
 * the normal sign-in flow, although the URL is in {@link UNAUTHORIZED_EXEMPT}.
 */
export const SESSION_PROBE = new HttpContextToken<boolean>(() => false);

/** State-changing methods that must carry `Content-Type: application/json` (ADR-0007 CSRF rule). */
const STATE_CHANGING_METHODS: readonly string[] = ['POST', 'PUT', 'PATCH', 'DELETE'];

/**
 * API interceptor for `/api/v1/**`:
 * - POST/PUT/PATCH/DELETE always send `Content-Type: application/json` and `{}` when body-less (ADR-0007 CSRF rule).
 * - 401 (except login/me/logout) → clear session, navigate to `/sign-in?returnUrl=…`.
 * - Errors are normalised to `ApiError` (ProblemDetails `detail` → user-facing message).
 * - Reachability failures (0/502/503/504) are reported to the connection banner; successes clear it.
 * Never logs request bodies (credentials).
 */
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith(API_BASE)) return next(req);

  const auth = inject(AuthService);
  const connection = inject(ConnectionService);

  let request = req;
  if (STATE_CHANGING_METHODS.includes(req.method)) {
    request = req.clone({
      body: req.body ?? {},
      setHeaders: { 'Content-Type': 'application/json' },
    });
  }

  return next(request).pipe(
    tap((event) => {
      if (event instanceof HttpResponse) connection.recordSuccess();
    }),
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse)) return throwError(() => error);
      const apiError = ApiError.fromHttp(error);
      if (isReachabilityFailure(error.status)) {
        connection.reportFailure();
      } else {
        // Any HTTP answer from the backend proves reachability.
        connection.recordReachable();
      }
      const exempt = UNAUTHORIZED_EXEMPT.includes(req.url) && !req.context.get(SESSION_PROBE);
      if (apiError.kind === 'unauthorized' && !exempt) {
        auth.handleUnauthorized();
      }
      return throwError(() => apiError);
    }),
  );
};
