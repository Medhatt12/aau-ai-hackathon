import * as path from 'node:path';

export const BASE_URL = process.env.SPACEPULSE_BASE_URL ?? 'http://localhost:8080';

export interface DemoUser {
  readonly key: 'emma' | 'felix';
  readonly email: string;
  readonly displayName: string;
  readonly roleLabel: string;
  readonly passwordEnv: string;
}

export const EMMA: DemoUser = {
  key: 'emma',
  email: process.env.SPACEPULSE_E2E_EMMA_EMAIL ?? 'emma@spacepulse.local',
  displayName: 'Emma',
  roleLabel: 'Employee',
  passwordEnv: 'SPACEPULSE_DEMO_PASSWORD_EMMA',
};

export const FELIX: DemoUser = {
  key: 'felix',
  email: process.env.SPACEPULSE_E2E_FELIX_EMAIL ?? 'felix@spacepulse.local',
  displayName: 'Felix',
  roleLabel: 'Facility manager',
  passwordEnv: 'SPACEPULSE_DEMO_PASSWORD_FELIX',
};

/** Reads a password from the environment. Never log the return value. */
export function passwordOf(user: DemoUser): string {
  const value = process.env[user.passwordEnv];
  if (!value) {
    throw new Error(`Environment variable ${user.passwordEnv} is not set (see tests/e2e/README.md).`);
  }
  return value;
}

/** A password that is guaranteed not to be the real one. */
export function wrongPasswordFor(user: DemoUser): string {
  return `${passwordOf(user)}-definitely-wrong`;
}

export const AUTH_DIR = path.join(__dirname, '..', '.auth');
export const storageStateFor = (user: DemoUser): string => path.join(AUTH_DIR, `${user.key}.json`);

export const EVIDENCE_DIR = path.join(__dirname, '..', '..', '..', 'docs', 'quality', 'evidence', 'ITER-00');

/** Seed data (docs/architecture/seed-data.md): 7 rooms, 6 simulated devices. */
export const SEEDED_ROOM_COUNT = 7;
export const SEEDED_DEVICE_COUNT = 6;
