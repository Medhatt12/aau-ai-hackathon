import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from '../../contracts/rest-spacepulse-api-v1';

export type ApiErrorKind =
  | 'network'
  | 'unauthorized'
  | 'forbidden'
  | 'rate-limited'
  | 'server'
  | 'client';

/**
 * Normalised API error produced by the HTTP interceptor from an `HttpErrorResponse`
 * carrying RFC 9457 ProblemDetails (rest-api-v1 §3). Never contains request bodies.
 */
export class ApiError extends Error {
  constructor(
    readonly kind: ApiErrorKind,
    readonly status: number,
    readonly code: string | null,
    /** ProblemDetails `detail` — the user-facing message quoted in AC, if the server sent one. */
    readonly detail: string | null,
    /** Seconds from the `Retry-After` header (429), if present and parseable. */
    readonly retryAfterSeconds: number | null,
  ) {
    super(detail ?? `HTTP ${status}`);
    this.name = 'ApiError';
  }

  static fromHttp(error: HttpErrorResponse, now: Date = new Date()): ApiError {
    const problem = readProblem(error.error);
    return new ApiError(
      kindForStatus(error.status),
      error.status,
      problem?.code ?? null,
      problem?.detail ?? null,
      error.status === 429 ? parseRetryAfter(error.headers?.get('Retry-After') ?? null, now) : null,
    );
  }
}

export function kindForStatus(status: number): ApiErrorKind {
  if (status === 0) return 'network';
  if (status === 401) return 'unauthorized';
  if (status === 403) return 'forbidden';
  if (status === 429) return 'rate-limited';
  if (status >= 500) return 'server';
  return 'client';
}

/** Gateway-type failures that may mean the backend is unreachable (spec "Disconnected"). */
export function isReachabilityFailure(status: number): boolean {
  return status === 0 || status === 502 || status === 503 || status === 504;
}

/** `Retry-After` is either delay-seconds or an HTTP-date (RFC 9110 §10.2.3). */
export function parseRetryAfter(value: string | null, now: Date): number | null {
  if (value === null) return null;
  const trimmed = value.trim();
  if (trimmed === '') return null;
  if (/^\d+$/.test(trimmed)) return Number.parseInt(trimmed, 10);
  const date = Date.parse(trimmed);
  if (Number.isNaN(date)) return null;
  return Math.max(0, Math.ceil((date - now.getTime()) / 1000));
}

function readProblem(body: unknown): ProblemDetails | null {
  let value: unknown = body;
  if (typeof value === 'string') {
    try {
      value = JSON.parse(value) as unknown;
    } catch {
      return null;
    }
  }
  if (typeof value !== 'object' || value === null) return null;
  const record = value as Record<string, unknown>;
  return {
    code: typeof record['code'] === 'string' ? record['code'] : undefined,
    detail: typeof record['detail'] === 'string' ? record['detail'] : undefined,
    title: typeof record['title'] === 'string' ? record['title'] : undefined,
    status: typeof record['status'] === 'number' ? record['status'] : undefined,
  };
}

export function asApiError(error: unknown): ApiError {
  if (error instanceof ApiError) return error;
  if (error instanceof HttpErrorResponse) return ApiError.fromHttp(error);
  return new ApiError('network', 0, null, null, null);
}
