import { EMMA, storageStateFor } from '../support/env';
import { expect, test } from '../support/fixtures';

/**
 * SEC-T07-02 / CR-T07-01: proves that the CSP guard fixture (support/fixtures.ts) really detects violations —
 * otherwise "0 CSP violations" in all other specs would be meaningless. The injected inline script must be
 * blocked by `script-src 'self'`; the guard must record it. The list is cleared afterwards so this test passes.
 */
test.use({ storageState: storageStateFor(EMMA) });

test('CSP guard self-test: an injected inline <script> is blocked and recorded as a violation', async ({
  page,
  cspViolations,
}) => {
  await page.goto('/rooms');
  await expect(page.getByRole('heading', { level: 1, name: 'Find a room' })).toBeVisible();
  expect(cspViolations, 'no violation from the app itself').toEqual([]);

  const executed = await page.evaluate(() => {
    (window as unknown as { __qaInline?: boolean }).__qaInline = false;
    const s = document.createElement('script');
    s.textContent = 'window.__qaInline = true;';
    document.body.appendChild(s);
    return (window as unknown as { __qaInline?: boolean }).__qaInline;
  });
  expect(executed, 'inline script must not execute under the CSP').toBe(false);
  await expect.poll(() => cspViolations.length, { timeout: 5_000 }).toBeGreaterThan(0);
  test.info().annotations.push({ type: 'guard recorded', description: cspViolations.join(' || ').slice(0, 600) });
  expect(cspViolations.some((v) => /script-src/.test(v))).toBe(true);
  await page.waitForTimeout(1_000); // let duplicate/late reports of the same injected script arrive
  cspViolations.length = 0; // expected violation consumed — the auto assertion must see an empty list
});
