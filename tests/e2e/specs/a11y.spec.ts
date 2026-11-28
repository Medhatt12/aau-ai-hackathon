import { expect, test } from '../support/fixtures';
import { axeScan } from '../support/axe';
import { EMMA, FELIX, storageStateFor } from '../support/env';

/**
 * Accessibility: axe-core WCAG 2.x A/AA scans — REPORT ONLY (violations written to
 * docs/quality/evidence/ITER-00/axe-<page>.json and listed in the QA report; scans never fail a test) —
 * plus keyboard-only checks (UX-SH-13, UX-SH-16 / UX-05), which DO assert.
 * The sign-in ERROR state (wrong password) is scanned in sign-in.spec.ts to reuse its single wrong login.
 */

test('axe: sign-in page', async ({ page }) => {
  await page.goto('/sign-in');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await axeScan(page, 'sign-in');
});

test('axe: sign-in empty-submit state (client validation, no login request)', async ({ page }) => {
  await page.goto('/sign-in');
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  await page.getByRole('button', { name: 'Sign in', exact: true }).click();
  const summary = page.getByTestId('error-summary');
  await expect(summary).toBeFocused();
  await expect(page.getByLabel('Email')).toHaveAttribute('aria-invalid', 'true');
  await expect(page.locator('#password')).toHaveAttribute('aria-invalid', 'true');
  await axeScan(page, 'sign-in-empty-submit');
});

test('UX-05 / UX-SH-16: password toggle by keyboard — name "Show password" ↔ "Hide password", no aria-pressed/aria-label', async ({
  page,
}) => {
  await page.goto('/sign-in');
  const email = page.getByLabel('Email');
  await expect(email).toBeFocused(); // initial focus on Email
  await page.keyboard.press('Tab');
  await expect(page.locator('#password')).toBeFocused();
  await page.keyboard.press('Tab');

  const toggle = page.getByTestId('password-toggle');
  await expect(toggle).toBeFocused();
  await expect(toggle).toHaveAccessibleName('Show password');
  await expect(toggle).toHaveText('Show password'); // visible "Show" + sr-only " password"
  await expect(toggle).not.toHaveAttribute('aria-pressed', /.*/);
  await expect(toggle).not.toHaveAttribute('aria-label', /.*/);
  await expect(page.locator('#password')).toHaveAttribute('type', 'password');

  await page.keyboard.press('Enter');
  await expect(toggle).toBeFocused();
  await expect(page.getByRole('button', { name: 'Hide password', exact: true })).toBeVisible();
  await expect(toggle).toHaveAccessibleName('Hide password');
  await expect(page.locator('#password')).toHaveAttribute('type', 'text');
  await expect(toggle).not.toHaveAttribute('aria-pressed', /.*/);

  await page.keyboard.press('Space');
  await expect(toggle).toHaveAccessibleName('Show password');
  await expect(page.locator('#password')).toHaveAttribute('type', 'password');
});

test.describe('Emma', () => {
  test.use({ storageState: storageStateFor(EMMA) });

  test('axe: rooms + not permitted', async ({ page }) => {
    await page.goto('/rooms');
    await expect(page.getByTestId('result-summary')).toBeVisible();
    await axeScan(page, 'rooms-emma');
    await page.goto('/admin/devices');
    await expect(page.getByTestId('not-permitted')).toBeVisible();
    await axeScan(page, 'not-permitted-emma');
  });

  test('UX-SH-13 keyboard: skip link is the first Tab stop of the page, visible on focus; Enter moves focus to main', async ({
    page,
  }) => {
    await page.goto('/rooms');
    await expect(page.getByTestId('result-summary')).toBeVisible();
    // Spec §Focus: every route change (incl. initial load) focuses the page h1 (tabindex=-1).
    await expect(page.getByRole('heading', { level: 1, name: 'Find a room' })).toBeFocused();

    // Skip link is the first tabbable element in document order (before brand, nav, Sign out).
    const firstTabbable = await page.evaluate(() => {
      const el = Array.from(
        document.querySelectorAll<HTMLElement>('a[href], button, input, select, textarea, [tabindex]'),
      ).find((e) => e.tabIndex >= 0 && !(e as HTMLButtonElement).disabled);
      return el?.textContent?.trim() ?? null;
    });
    expect(firstTabbable).toBe('Skip to main content');

    // Keyboard only: from the h1, Tab onward through the page (ITER-01: search form + result cards), until focus
    // leaves the document and wraps to the top. The first element focused inside the page header area must be
    // the skip link (never brand/nav/Sign out first).
    const skip = page.getByRole('link', { name: 'Skip to main content' });
    const stops: string[] = [];
    for (let i = 0; i < 80 && !(await skip.evaluate((el) => el === document.activeElement)); i++) {
      await page.keyboard.press('Tab');
      stops.push(await page.evaluate(() => document.activeElement?.textContent?.trim().slice(0, 30) ?? 'null'));
    }
    test.info().annotations.push({ type: 'Tab stops from load until skip link', description: stops.join(' → ') });
    await expect(skip).toBeFocused();
    expect(stops.filter((s) => /^(SpacePulse|Rooms|Sign out)$/.test(s)), 'no header stop before skip link').toEqual([]);
    await expect(skip).toBeVisible();
    const box = await skip.boundingBox();
    expect(box && box.width > 1 && box.height > 1, 'skip link visibly rendered when focused').toBe(true);

    await page.keyboard.press('Enter');
    await expect(page.getByRole('main')).toBeFocused();
    await expect(page).toHaveURL(/\/rooms$/); // handled in-app, no navigation to #main

    // Next Tab must not go back into the header.
    await page.keyboard.press('Tab');
    expect(await page.evaluate(() => !!document.activeElement?.closest('header')), 'focus after skip not in header').toBe(
      false,
    );
  });
});

test.describe('Felix', () => {
  test.use({ storageState: storageStateFor(FELIX) });
  test('axe: devices', async ({ page }) => {
    await page.goto('/admin/devices');
    await expect(page.getByTestId('device-row').first()).toBeVisible();
    await axeScan(page, 'devices-felix');
  });
});
