import * as fs from 'node:fs';
import { request } from '@playwright/test';
import { AUTH_DIR, BASE_URL, BEN, EMMA, FELIX, storageStateFor } from './env';

/** Ends the stored sessions server-side and deletes the cookie files. */
export default async function globalTeardown(): Promise<void> {
  for (const user of [EMMA, BEN, FELIX]) {
    const file = storageStateFor(user);
    if (!fs.existsSync(file)) continue;
    const ctx = await request.newContext({
      baseURL: BASE_URL,
      storageState: file,
      extraHTTPHeaders: { Origin: BASE_URL },
    });
    await ctx.post('/api/v1/auth/logout', { data: {} }).catch(() => undefined);
    await ctx.dispose();
  }
  fs.rmSync(AUTH_DIR, { recursive: true, force: true });
}
