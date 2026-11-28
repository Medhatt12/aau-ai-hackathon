import * as fs from 'node:fs';
import { request } from '@playwright/test';
import { AUTH_DIR, BASE_URL, BEN, EMMA, FELIX, passwordOf, storageStateFor } from './env';

/**
 * Signs in Emma, Ben and Felix once via the API (3 of the 5 logins/min budget) and stores their
 * session cookies under tests/e2e/.auth (git-ignored, deleted again by global teardown).
 */
export default async function globalSetup(): Promise<void> {
  fs.mkdirSync(AUTH_DIR, { recursive: true });
  for (const user of [EMMA, BEN, FELIX]) {
    const ctx = await request.newContext({ baseURL: BASE_URL, extraHTTPHeaders: { Origin: BASE_URL } });
    const res = await ctx.post('/api/v1/auth/login', { data: { email: user.email, password: passwordOf(user) } });
    if (res.status() !== 200) {
      throw new Error(`Global setup: login for ${user.key} returned ${res.status()} (expected 200).`);
    }
    await ctx.storageState({ path: storageStateFor(user) });
    await ctx.dispose();
  }
}
