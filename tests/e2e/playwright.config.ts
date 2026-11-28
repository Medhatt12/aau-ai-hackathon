import { defineConfig, devices } from '@playwright/test';

/**
 * SpacePulse E2E (ITER-00 QA, ITER-00-T08).
 * Runs against an already running stack (deploy/scripts/start.ps1); it never starts or stops services.
 * Credentials come ONLY from environment variables (see README.md) — never hard-code them here.
 *
 * Login rate limit is 5 / min per client IP (ADR-0007). The suite is designed to use ≤ 4 logins per run
 * (global setup: Emma + Felix; UI: Emma valid, Emma wrong password) and runs serially with 1 worker.
 */
export const BASE_URL = process.env.SPACEPULSE_BASE_URL ?? 'http://localhost:8080';

export default defineConfig({
  testDir: './specs',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  reporter: [['list'], ['json', { outputFile: 'test-results/results.json' }]],
  globalSetup: './support/global-setup.ts',
  globalTeardown: './support/global-teardown.ts',
  use: {
    baseURL: BASE_URL,
    // Same-origin Origin header for API POSTs made through Playwright request contexts (CSRF rule F-03).
    extraHTTPHeaders: { Origin: BASE_URL },
    trace: 'off', // traces would capture typed credentials — keep off
    screenshot: 'off',
    video: 'off',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1280, height: 800 } } }],
});
