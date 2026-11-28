import { request } from '@playwright/test';
import { expect, test } from '../support/fixtures';
import { axeScan } from '../support/axe';
import { captureAtWidths } from '../support/evidence';
import { BASE_URL, EMMA, passwordOf, SEEDED_ROOM_COUNT, wrongPasswordFor } from '../support/env';

/**
 * US-002 sign-in / sign-out journeys (UI). Fresh, cookie-less browser contexts.
 * Uses 2 logins (1 wrong, 1 valid) of the 5/min budget.
 */
test.describe.configure({ mode: 'serial' });

const SESSION_COOKIE = /spacepulse/i;

test('US-002-AC3: unauthenticated deep link /admin/devices shows the sign-in page; APIs answer 401', async ({
  page,
}) => {
  await page.goto('/admin/devices');
  await expect(page).toHaveURL(/\/sign-in/);
  await expect(page.getByRole('heading', { level: 1, name: 'Sign in to SpacePulse' })).toBeVisible();

  for (const url of ['/api/v1/auth/me', '/api/v1/rooms', '/api/v1/devices']) {
    const res = await page.request.get(url);
    expect(res.status(), `${url} without session`).toBe(401);
  }
});

test('US-002-AC2: wrong password shows exactly "Invalid sign-in" and creates no session', async ({ page, context }) => {
  await page.goto('/sign-in');
  await expect(page.getByRole('heading', { level: 1, name: 'Sign in to SpacePulse' })).toBeVisible();
  await captureAtWidths(page, 'sign-in-empty', async () => {
    await expect(page.getByLabel('Email')).toBeVisible();
  });

  await page.getByLabel('Email').fill(EMMA.email);
  await page.locator('#password').fill(wrongPasswordFor(EMMA));
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();

  const message = page.getByTestId('error-summary-message');
  await expect(message).toHaveText('Invalid sign-in', { useInnerText: true });
  expect((await message.innerText()).trim()).toBe('Invalid sign-in');
  // No field hint: neither field is marked invalid; summary receives focus (UX-SH-02).
  await expect(page.locator('[aria-invalid="true"]')).toHaveCount(0);
  await expect(page.getByTestId('error-summary')).toBeFocused();
  await expect(page).toHaveURL(/\/sign-in/);

  // No session created.
  const cookies = await context.cookies();
  expect(cookies.filter((c) => SESSION_COOKIE.test(c.name))).toHaveLength(0);
  expect((await page.request.get('/api/v1/auth/me')).status()).toBe(401);

  // UX-SH-16: summary is a labelled group described by the message.
  const summary = page.getByTestId('error-summary');
  await expect(summary).toHaveAttribute('role', 'group');
  await expect(summary).toHaveAttribute('aria-labelledby', 'error-summary-heading');
  await expect(summary).toHaveAttribute('aria-describedby', 'error-summary-message');
  await expect(page.getByRole('group', { name: 'There is a problem' })).toHaveAccessibleDescription('Invalid sign-in');

  // UX-01 / UX-SH-13 (v1.1): axe scan of the error state, with focus still on the summary (no re-login needed).
  await expect(summary).toBeFocused();
  await axeScan(page, 'sign-in-error');
  await expect(summary).toBeFocused();

  // UX-07 evidence: screenshots taken while the summary has focus (the wrong password stays in the masked
  // type=password field — never shown in clear text; clearing it would move focus away from the summary).
  await expect(page.locator('#password')).toHaveAttribute('type', 'password');
  await captureAtWidths(page, 'sign-in-error', async () => {
    await expect(message).toBeVisible();
    await expect(summary).toBeFocused();
  });
});

test('US-002-AC1 + AC5: Emma signs in, sees name/role and 7 rooms within 2 s; sign-out invalidates the old session', async ({
  page,
  context,
}) => {
  await page.goto('/sign-in');
  await page.getByLabel('Email').fill(EMMA.email);
  await page.locator('#password').fill(passwordOf(EMMA));

  const started = Date.now();
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  await expect(page).toHaveURL(/\/rooms$/, { timeout: 2_000 });
  const userBlock = page.getByTestId('user-block');
  await expect(userBlock).toContainText(EMMA.displayName, { timeout: 2_000 });
  await expect(userBlock).toContainText(EMMA.roleLabel, { timeout: 2_000 });
  // ITER-01 (FEAT-002, room-discovery spec v2): /rooms is "Find a room"; the initial default search lists every
  // seeded room either under "Available rooms" (cards) or "Not available for this time" (people = 1 → none too small).
  const roomNames = page.locator('[data-testid="room-card"] h3, [data-testid="unavailable-rooms"] li');
  await expect(roomNames).toHaveCount(SEEDED_ROOM_COUNT, { timeout: 2_000 });
  const elapsedMs = Date.now() - started;
  test.info().annotations.push({ type: 'US-002-AC1 sign-in → rooms + shell (ms)', description: String(elapsedMs) });
  expect(elapsedMs, 'sign-in to room overview incl. name, role and room list').toBeLessThanOrEqual(2_000);

  await expect(page.getByRole('heading', { level: 1, name: 'Find a room' })).toBeVisible();
  await expect(page).toHaveTitle('Find a room — SpacePulse');
  // Every room is shown with its capacity; no live status ("Free") on this page in ITER-01.
  await expect(page.locator('main').getByText(/Capacity \d+/)).toHaveCount(SEEDED_ROOM_COUNT);
  await expect(page.getByText('Free', { exact: true })).toHaveCount(0);

  // Capture the session cookie before signing out.
  const before = (await context.cookies()).filter((c) => SESSION_COOKIE.test(c.name));
  expect(before.length, 'session cookie set after valid sign-in').toBeGreaterThan(0);
  expect(before.every((c) => c.httpOnly), 'session cookie is HttpOnly').toBe(true);
  expect((await page.request.get('/api/v1/auth/me')).status()).toBe(200);

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(page).toHaveURL(/\/sign-in/);
  await expect(page.getByTestId('sign-in-notice')).toHaveText('You have signed out.');

  // Replay the OLD cookie in an independent client → 401 (server-side session end, not only cookie deletion).
  const replay = await request.newContext({
    baseURL: BASE_URL,
    extraHTTPHeaders: { Cookie: before.map((c) => `${c.name}=${c.value}`).join('; ') },
  });
  for (const url of ['/api/v1/auth/me', '/api/v1/rooms']) {
    expect((await replay.get(url)).status(), `${url} with old session cookie`).toBe(401);
  }
  await replay.dispose();

  // Browser Back must not render guarded content (UX-SH-07).
  await page.goBack();
  await expect(page).toHaveURL(/\/sign-in/);
});
