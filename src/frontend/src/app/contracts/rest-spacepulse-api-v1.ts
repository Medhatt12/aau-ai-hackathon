/**
 * Hand-written mirror of contract `rest:spacepulse-api@v1`
 * (docs/architecture/contracts/rest-api-v1.md). Only the resources consumed in ITER-00 are modelled.
 * Do not add fields that are not in the contract.
 */

export const API_BASE = '/api/v1';

/** Endpoint paths, named after contract row IDs. */
export const ApiPaths = {
  /** A1 `POST /auth/login` */
  login: `${API_BASE}/auth/login`,
  /** A2 `POST /auth/logout` */
  logout: `${API_BASE}/auth/logout`,
  /** A3 `GET /auth/me` */
  me: `${API_BASE}/auth/me`,
  /** R1 `GET /rooms` */
  rooms: `${API_BASE}/rooms`,
  /** D1 `GET /devices` (FacilityManager) */
  devices: `${API_BASE}/devices`,
} as const;

/** §4 health endpoints (outside `/api/v1`). `GET /health/live` → `text/plain` "Healthy". */
export const HealthPaths = {
  live: '/health/live',
} as const;

export type Role = 'Employee' | 'FacilityManager';

/** `Me` (A1, A3) */
export interface Me {
  readonly userId: string;
  readonly displayName: string;
  readonly role: Role;
}

/** A1 request body */
export interface LoginRequest {
  readonly email: string;
  readonly password: string;
}

/** `Room` (R1) */
export interface Room {
  readonly roomId: string;
  readonly name: string;
  readonly capacity: number;
  readonly equipment: readonly string[];
}

export type EvidenceClass = 'SIMULATED' | 'HW-PHYSICAL' | 'HW-REMOTE';
export type DeviceConnection = 'Online' | 'Offline' | 'Unknown';

/** `Device` (D1) */
export interface Device {
  readonly deviceId: string;
  readonly roomId: string;
  readonly evidenceClass: EvidenceClass;
  readonly connection: DeviceConnection;
  /** Backend receipt time of last valid message; omitted if never seen. */
  readonly lastSeenUtc?: string;
  readonly softwareVersion?: string;
}

/** RFC 9457 ProblemDetails (§3). */
export interface ProblemDetails {
  readonly type?: string;
  readonly title?: string;
  readonly status?: number;
  readonly detail?: string;
  readonly code?: string;
  readonly traceId?: string;
  readonly errors?: Readonly<Record<string, readonly string[]>>;
}

/** Problem codes referenced by the SPA in ITER-00 (§3). */
export type ProblemCode =
  | 'auth.required'
  | 'auth.invalid-credentials'
  | 'auth.forbidden'
  | 'auth.rate-limited'
  | 'request.origin-invalid'
  | 'request.json-required'
  | 'validation.failed'
  | 'resource.not-found'
  | 'server.error';
