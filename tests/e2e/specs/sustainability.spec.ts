import * as path from 'node:path';
import type { Page } from '@playwright/test';
import { expect, guardContext, test } from '../support/fixtures';
import { axeSeriousOrCritical } from '../support/axe';
import { BASE_URL, EMMA, EVIDENCE_DIR, FELIX, storageStateFor } from '../support/env';
import { captureAtWidths } from '../support/evidence';
import { expectNoHorizontalScroll, expectUx08Header } from '../support/shell';

/**
 * ITER-04 QA (ITER-04-T06) — FEAT-008 US-023 demo-observable AC + UX walk-through items W5–W10 (UXR-ITER04-c1)
 * and shell UX-SH-20 widths. Uses sessions from global setup — no extra logins. All figures are SIMULATED estimates.
 */
test.describe.configure({ timeout: 180_000 });

const API = '/api/v1/sustainability/today';
const FELIX_LINKS = ['Rooms', 'My bookings', 'Live', 'Devices', 'Sustainability'] as const;
const EMMA_LINKS = ['Rooms', 'My bookings', 'Live'] as const;
const UX_SH_20_WIDTHS = [320, 360, 399, 400, 639, 640, 1024, 1279, 1280] as const;

interface Today {
  asOfUtc: string;
  ecoHours: number;
  estimatedKwh: number;
  estimatedCo2eKg: number;
  powerDeltaKw: number;
  emissionFactorKgPerKwh: number;
  evidenceClasses: string[];
  roomHoursRecovered: { hours: number; releasedBookings: number };
  rooms: { roomId: string; ecoHours: number; estimatedKwh: number }[];
}

function note(type: string, description: string): void {
  test.info().annotations.push({ type, description });
}

const kpiValue = (page: Page, id: string) => page.getByTestId(id).getByTestId('kpi-value');
const hoursOf = async (page: Page): Promise<number> =>
  parseFloat(((await kpiValue(page, 'kpi-eco-time').textContent()) ?? '').replace(/[^\d.]/g, ''));

async function openDashboard(page: Page): Promise<void> {
  await page.goto('/sustainability');
  await expect(page.getByRole('heading', { level: 1, name: 'Sustainability' })).toBeVisible();
  await expect(page.getByTestId('sus-header-line')).toBeVisible();
}

test.describe('Felix (FacilityManager)', () => {
  test.use({ storageState: storageStateFor(FELIX) });

  test('US-023-AC1/AC2/AC5/AC6/AC9 (D): nav item, Estimate + formula + assumptions visible, 6 rooms, Atlas note, SIMULATED notice, As of; copy scan; API consistency', async ({
    page,
  }) => {
    await page.goto('/rooms');
    const nav = page.getByRole('navigation', { name: 'Main' });
    await nav.getByRole('link', { name: 'Sustainability', exact: true }).click();
    await expect(page).toHaveURL(/\/sustainability\s*$/);
    await expect(page).toHaveTitle('Sustainability — SpacePulse');
    await expect(page.getByRole('heading', { level: 1, name: 'Sustainability' })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Sustainability', exact: true })).toHaveAttribute('aria-current', 'page');

    // Header: "Today since 00:00 · As of HH:MM:SS · updates every 30 s".
    await expect(page.getByTestId('sus-header-line')).toHaveText(/^\s*Today since 00:00 · As of \d{2}:\d{2}:\d{2} · updates every 30 s\s*$/);
    await expect(page.getByTestId('sus-simulated-notice')).toHaveText(
      'SIMULATED data — rooms and indicators are simulated; figures are estimates, not measurements.',
    );

    // KPI tiles (AC2/AC6/AC9).
    await expect(kpiValue(page, 'kpi-energy')).toHaveText(/^\s*Estimate: \d+\.\d{2} kWh\s*$/);
    await expect(kpiValue(page, 'kpi-co2e')).toHaveText(/^\s*≈ \d+\.\d{2} kg CO2e \(Estimate\)\s*$/);
    await expect(page.getByTestId('kpi-co2e')).toContainText('Emission factor: 0.2 kg CO2e/kWh (configured assumption)');
    await expect(kpiValue(page, 'kpi-eco-time')).toHaveText(/^\s*\d+\.\d{2} h\s*$/);
    await expect(kpiValue(page, 'kpi-room-hours')).toHaveText(/^\s*\d+\.\d{2} h\s*$/);
    await expect(page.getByTestId('kpi-eco-time'), 'Eco time carries SIMULATED').toContainText('SIMULATED');
    await expect(page.getByTestId('kpi-room-hours'), 'Room-hours carries SIMULATED').toContainText('SIMULATED');
    await expect(page.getByTestId('kpi-room-hours')).toContainText(/released today/);

    // Calculation + assumptions visible without interaction (AC2).
    const calc = page.getByTestId('sus-calculation');
    await expect(calc).toBeVisible();
    await expect(calc).toContainText('kWh_est = Σ rooms (Eco hours × room power delta kW)');
    await expect(calc).toContainText('Only confirmed Eco time is counted');
    const assumptions = page.getByTestId('sus-assumptions');
    await expect(assumptions).toBeVisible();
    await expect(assumptions).toContainText('Power delta: 0.5 kW per room (configured assumption)');
    await expect(assumptions).toContainText('Emission factor: 0.2 kg CO2e/kWh (configured assumption)');
    await expect(assumptions, 'non-default Eco timers shown (US-020-AC9 / US-023-AC6)').toContainText(
      'Eco after 1 min vacant · Eco re-switch ≥ 1 min (demo setting)',
    );
    note('assumptions', (await assumptions.innerText()).replace(/\n/g, ' | '));

    // Per-room breakdown (AC5): 6 device rooms, Atlas not listed, note present, Mode text like the board.
    const rows = page.getByTestId('sus-row');
    await expect(rows).toHaveCount(6);
    await expect(page.getByTestId('sus-table')).not.toContainText('Atlas');
    await expect(page.getByTestId('sus-no-indicator')).toHaveText('Atlas: no sensor — never switched to Eco');
    for (let i = 0; i < 6; i++) {
      await expect(rows.nth(i).getByTestId('mode-text')).toHaveText(
        /^\s*(Eco|Comfort)( \((confirmed|pending|confirmed late)\)| — Unconfirmed \(.+\))\s*$/,
      );
    }
    await expect(page.getByRole('heading', { level: 2, name: 'Rooms with a simulated indicator (6)' })).toBeVisible();

    // UI ↔ API consistency (AC2/AC5): kWh = Eco hours × 0.5 ± 0.01; totals = Σ rows (unrounded).
    const res = await page.request.get(API);
    expect(res.status()).toBe(200);
    const t = (await res.json()) as Today;
    expect(t.powerDeltaKw).toBe(0.5);
    expect(t.emissionFactorKgPerKwh).toBe(0.2);
    expect(t.rooms.map((r) => r.roomId).sort()).toEqual(['cygnus', 'lyra', 'nova', 'orion', 'polaris', 'vega']);
    expect(Math.abs(t.estimatedKwh - t.ecoHours * 0.5)).toBeLessThanOrEqual(0.01);
    expect(Math.abs(t.estimatedCo2eKg - t.estimatedKwh * 0.2)).toBeLessThanOrEqual(0.01);
    expect(Math.abs(t.rooms.reduce((s, r) => s + r.ecoHours, 0) - t.ecoHours)).toBeLessThanOrEqual(0.0001);
    expect(t.evidenceClasses).toContain('SIMULATED');
    note('API today', `ecoHours=${t.ecoHours} kWh=${t.estimatedKwh} co2e=${t.estimatedCo2eKg} roomHours=${t.roomHoursRecovered.hours} released=${t.roomHoursRecovered.releasedBookings}`);
    note('UI kWh', (await kpiValue(page, 'kpi-energy').textContent())?.trim() ?? '');
    const uiHours = await hoursOf(page);
    expect(uiHours, 'UI hours within the API figure (page loaded before the API call)').toBeLessThanOrEqual(
      Math.round(t.ecoHours * 100) / 100 + 0.01,
    );

    // AC6 copy scan: no "measured", "actual", "€", accuracy percentage.
    const text = await page.getByRole('main').innerText();
    expect(text).not.toMatch(/\bmeasured\b/i);
    expect(text).not.toMatch(/\bactual\b/i);
    expect(text).not.toMatch(/€|saved €/);
    expect(text).not.toMatch(/\d\s?%|accuracy/i);

    // W5: full-page evidence at 1280 (+ 360 / 320 cards, W7).
    await captureAtWidths(page, 'sustainability-felix', async (width) => {
      await expect(page.getByTestId('kpi-energy')).toBeVisible();
      if (width < 768) {
        await expect(page.getByTestId('sus-cards')).toBeVisible();
        await expect(page.getByTestId('sus-table')).toBeHidden();
        await expect(page.getByTestId('sus-cards-total')).toHaveText(/^\s*Total \(.+\): \d+\.\d{2} h · Estimate \d+\.\d{2} kWh\s*$/);
        const refresh = await page.getByTestId('sus-refresh').boundingBox();
        expect(refresh?.height ?? 0, 'Refresh ≥ 44 px high (narrow)').toBeGreaterThanOrEqual(44);
        await expectNoHorizontalScroll(page, `sustainability @${width}`);
      }
    }, [1280, 360, 320]);
  });

  test('US-023-AC8 (D) / W6: "As of" advances within ≤ 30 s without reload and confirmed Eco hours increase over ≥ 60 s', async ({
    page,
  }) => {
    await openDashboard(page);
    const asOf = page.getByTestId('sus-header-line').locator('time');
    const first = (await asOf.getAttribute('datetime')) ?? '';
    const h0 = await hoursOf(page);
    const k0 = (await kpiValue(page, 'kpi-energy').textContent())?.trim();
    const t0 = Date.now();
    let requests = 0;
    page.on('request', (r) => {
      if (r.url().includes(API)) requests++;
    });
    await expect(asOf).not.toHaveAttribute('datetime', first, { timeout: 35_000 });
    note('AC8 first auto-refresh after (ms)', String(Date.now() - t0));
    // Wait ≥ 60 s since first read, then compare (accrual of open confirmed Eco intervals).
    await page.waitForTimeout(Math.max(0, 66_000 - (Date.now() - t0)));
    await expect(asOf).not.toHaveAttribute('datetime', first);
    const h1 = await hoursOf(page);
    const k1 = (await kpiValue(page, 'kpi-energy').textContent())?.trim();
    note('AC8 Eco hours before → after ≥ 60 s', `${h0} h → ${h1} h; ${k0} → ${k1}; auto-refresh requests seen: ${requests}`);
    expect(h1, 'Eco hours increased (≥ 1 room in Eco (confirmed))').toBeGreaterThan(h0);
    expect(requests, 'auto refresh at least every 30 s (≥ 2 in ~66 s)').toBeGreaterThanOrEqual(2);

    // Manual refresh works (button), still SIMULATED.
    await page.getByTestId('sus-refresh').click();
    await expect(page.getByTestId('sus-refresh')).toHaveText(/Refresh/);
  });

  test('W8 / UX-ES-16: axe 0 serious/critical on /sustainability (loaded, 1280 and 360); keyboard: only Refresh is focusable in the page content', async ({
    page,
  }) => {
    await openDashboard(page);
    await expect(kpiValue(page, 'kpi-energy')).toBeVisible();
    expect.soft(await axeSeriousOrCritical(page, 'sustainability-felix-1280'), 'axe /sustainability 1280').toEqual([]);
    await page.setViewportSize({ width: 360, height: 800 });
    await expect(page.getByTestId('sus-cards')).toBeVisible();
    expect.soft(await axeSeriousOrCritical(page, 'sustainability-felix-360'), 'axe /sustainability 360').toEqual([]);
    await page.setViewportSize({ width: 1280, height: 800 });
    const focusables = await page
      .getByRole('main')
      .locator('a[href], button, input, select, textarea, [tabindex]:not([tabindex="-1"])')
      .evaluateAll((els) => els.filter((e) => (e as HTMLElement).offsetParent !== null).map((e) => (e.textContent ?? '').trim()));
    note('focusable elements in main', focusables.join(' | '));
    expect(focusables).toEqual(['Refresh']);
  });

  test('UX-SH-20 / W9: Felix header at 320…1280 — 5 links visible and unclipped, one nav line ≥ 640, single-row header only ≥ 1280, role untruncated', async ({
    page,
  }) => {
    await openDashboard(page);
    await checkHeaderWidths(page, 'felix', FELIX_LINKS, 'Facility manager');
  });
});
test.describe('Emma (Employee)', () => {
  test.use({ storageState: storageStateFor(EMMA) });

  test('US-023-AC1 (D): no Sustainability nav item, /sustainability → Not permitted with h1 focus, API 403 without figures', async ({
    page,
  }) => {
    await page.goto('/rooms');
    const nav = page.getByRole('navigation', { name: 'Main' });
    await expect(nav.getByRole('link', { name: 'Rooms', exact: true })).toBeVisible();
    await expect(nav.getByRole('link', { name: 'Sustainability' })).toHaveCount(0);

    await page.goto('/sustainability');
    await expect(page).toHaveURL(/\/sustainability\s*$/);
    const np = page.getByTestId('not-permitted');
    await expect(np.getByRole('heading', { level: 1 })).toHaveText('Not permitted');
    await expect(np.getByRole('heading', { level: 1 })).toBeFocused();
    await expect(np).toContainText("Facility manager access needed. You're signed in as Emma (Employee).");
    await expect(page.getByTestId('kpi-energy')).toHaveCount(0);
    await expect(page.getByTestId('sus-simulated-notice')).toHaveCount(0);

    const res = await page.request.get(API);
    expect(res.status()).toBe(403);
    const body = await res.text();
    expect(body).not.toMatch(/ecoHours|estimatedKwh|orion/i);
    note('Emma API body', body.slice(0, 200));

    expect.soft(await axeSeriousOrCritical(page, 'sustainability-not-permitted-emma'), 'axe Not permitted').toEqual([]);
    await captureAtWidths(page, 'sustainability-not-permitted-emma', async () => {
      await expect(np).toBeVisible();
    }, [1280, 360]);
  });

  test('UX-SH-20 / W9: Emma header at 320…1280 — 3 links on one line, no horizontal scroll', async ({ page }) => {
    await page.goto('/rooms');
    await expect(page.getByRole('navigation', { name: 'Main' })).toBeVisible();
    await checkHeaderWidths(page, 'emma', EMMA_LINKS, 'Employee');
  });
});
test('UX-SH-21 / W10 (D, partial): signed-out deep link /sustainability → sign-in with returnUrl (no login performed)', async ({
  browser,
}) => {
  const ctx = await browser.newContext({
    baseURL: BASE_URL,
    extraHTTPHeaders: { Origin: BASE_URL },
    storageState: { cookies: [], origins: [] },
  });
  await guardContext(ctx);
  const page = await ctx.newPage();
  await page.goto('/sustainability');
  await expect(page).toHaveURL(/\/sign-in\?returnUrl=%2Fsustainability\s*$/);
  await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
  const res = await page.request.get(API);
  note('signed-out API status', String(res.status()));
  expect(res.status()).toBe(401);
  await ctx.close();
});

test('US-020 (D): /live axe 0 serious/critical as Emma (Employee view of the Mode row)', async ({ browser }) => {
  const ctx = await browser.newContext({
    baseURL: BASE_URL,
    extraHTTPHeaders: { Origin: BASE_URL },
    viewport: { width: 1280, height: 800 },
    storageState: storageStateFor(EMMA),
  });
  await guardContext(ctx);
  const page = await ctx.newPage();
  await page.goto('/live');
  await expect(page.getByTestId('room-tile')).toHaveCount(7);
  await expect(page.getByTestId('tile-mode').first()).toBeVisible();
  const modes = await page.getByTestId('tile-mode').getByTestId('mode-text').allInnerTexts();
  note('Emma board modes', modes.join(' | '));
  expect.soft(await axeSeriousOrCritical(page, 'live-modes-emma'), 'axe /live Emma').toEqual([]);
  await ctx.close();
});

/**
 * UX-SH-20 / W9 at every width: visible link texts exactly as specified ("Bookings" < 400 px), links inside the
 * viewport and unclipped, role untruncated, no horizontal scroll, nav on one line ≥ 640 px (and always for Employee),
 * single-row header iff ≥ 1280 px. Collects failures per width (all widths are evaluated), then asserts none.
 */
async function checkHeaderWidths(page: Page, who: string, links: readonly string[], roleLabel: string): Promise<void> {
  const failures: string[] = [];
  const nav = page.getByRole('navigation', { name: 'Main' });
  for (const width of UX_SH_20_WIDTHS) {
    await page.setViewportSize({ width, height: 800 });
    await page.waitForTimeout(150);
    const expected = links.map((l) => (l === 'My bookings' && width < 400 ? 'Bookings' : l));
    const shown = await nav
      .getByRole('link')
      .evaluateAll((els) => els.map((e) => (e as HTMLElement).innerText.replace(/\s+/g, ' ').trim()));
    const header = await page.getByRole('banner').boundingBox();
    await page.getByRole('banner').screenshot({ path: path.join(EVIDENCE_DIR, `header-${who}-${width}.png`) });
    try {
      expect(shown, `visible nav link texts @${width}`).toEqual(expected);
      if (width >= 640 || who === 'emma') {
        await expectUx08Header(page, roleLabel, expected);
      } else {
        for (const label of expected) {
          const link = nav.getByRole('link', { name: label, exact: true });
          const box = await link.boundingBox({ timeout: 2_000 });
          expect((box?.x ?? -1) >= 0 && (box?.x ?? 0) + (box?.width ?? 0) <= width, `${label} inside viewport`).toBe(true);
          const clip = await link.evaluate((el) => el.scrollWidth - el.clientWidth);
          expect(clip, `${label} not clipped`).toBeLessThanOrEqual(0);
        }
        const role = page.getByTestId('user-block').locator('span', { hasText: roleLabel }).last();
        const m = await role.evaluate((el) => ({ sw: el.scrollWidth, cw: el.clientWidth }));
        expect(m.sw, `role "${roleLabel}" untruncated`).toBeLessThanOrEqual(m.cw);
      }
      await expectNoHorizontalScroll(page, `${who} header @${width}`);
      const brand = await page.getByRole('banner').getByRole('link', { name: 'SpacePulse' }).boundingBox();
      const navRow = await page.getByTestId('nav-row').boundingBox();
      const sameRow = !!brand && !!navRow && navRow.y < brand.y + brand.height - 1;
      expect(sameRow, `single-row header iff width ≥ 1280`).toBe(width >= 1280);
      note(`${who} header @${width}`, `OK — height ${Math.round(header?.height ?? -1)} px, links [${shown.join(', ')}]`);
    } catch (e) {
      const msg = (e as Error).message.split('\n').slice(0, 6).join(' ').replace(/\s+/g, ' ');
      failures.push(`@${width}: ${msg}`);
      note(`${who} header @${width}`, `FAIL — links [${shown.join(', ')}] — ${msg}`);
    }
  }
  await page.setViewportSize({ width: 1280, height: 800 });
  expect(failures, `${who}: UX-SH-20 failures per width`).toEqual([]);
}