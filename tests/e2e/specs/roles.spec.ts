import { expect, test } from '../support/fixtures';
import { captureAtWidths } from '../support/evidence';
import { EMMA, FELIX, SEEDED_DEVICE_COUNT, SEEDED_ROOM_COUNT, storageStateFor } from '../support/env';
import { expectNarrowHeaderTwoRows, expectNoHorizontalScroll, MAX_NARROW_HEADER_PX_FM } from '../support/shell';

const NARROW_EVIDENCE_WIDTHS = [1280, 360, 320] as const;

/** US-002-AC4 (UI) and US-001-AC3 (UI evidence). Uses sessions from global setup — no extra logins. */

test.describe('Emma (Employee)', () => {
  test.use({ storageState: storageStateFor(EMMA) });

  test('rooms overview evidence (1280/360/320); UX-02 header ≤ 2 rows at 360/320', async ({ page }) => {
    await page.goto('/rooms');
    // ITER-01: "Find a room" — default search lists every seeded room as available card or "Not available" row.
    await expect(page.locator('[data-testid="room-card"] h3, [data-testid="unavailable-rooms"] li')).toHaveCount(
      SEEDED_ROOM_COUNT,
    );
    await captureAtWidths(
      page,
      'rooms-emma',
      async (width) => {
        await expect(page.getByTestId('user-block')).toContainText('Emma');
        await expect(page.getByTestId('user-block')).toContainText('Employee');
        if (width < 640) {
          await expectNarrowHeaderTwoRows(page, { pill: false });
          await expectNoHorizontalScroll(page, `rooms-emma @${width}`);
        }
      },
      NARROW_EVIDENCE_WIDTHS,
    );
  });

  test('US-002-AC4 UI: /admin/devices shows "Not permitted", no Devices nav, API 403 without device data', async ({
    page,
  }) => {
    await page.goto('/admin/devices');
    await expect(page).toHaveURL(/\/admin\/devices$/); // rendered in place, no redirect
    const notPermitted = page.getByTestId('not-permitted');
    await expect(notPermitted.getByRole('heading', { level: 1 })).toHaveText('Not permitted');
    await expect(notPermitted).toContainText("Facility manager access needed. You're signed in as Emma (Employee).");
    await expect(notPermitted.getByRole('link', { name: 'Go to rooms' })).toBeVisible();
    await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Devices' })).toHaveCount(0);
    await expect(page.getByTestId('device-row')).toHaveCount(0);

    const res = await page.request.get('/api/v1/devices');
    expect(res.status()).toBe(403);
    const body = await res.text();
    expect(body).not.toContain('sim-');
    expect(body).not.toContain('lastSeenUtc');

    await captureAtWidths(page, 'not-permitted-emma', async () => {
      await expect(notPermitted).toBeVisible();
    });
  });
});

test.describe('Felix (FacilityManager)', () => {
  test.use({ storageState: storageStateFor(FELIX) });

  test('US-001-AC3 UI: devices page lists 6 SIMULATED devices Online with last-seen advancing', async ({ page }) => {
    await page.goto('/admin/devices');
    await expect(page.getByRole('heading', { level: 1, name: 'Devices' })).toBeVisible();
    await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Devices' })).toHaveAttribute(
      'aria-current',
      'page',
    );

    const rows = page.getByTestId('device-row');
    await expect(rows).toHaveCount(SEEDED_DEVICE_COUNT);
    for (let i = 0; i < SEEDED_DEVICE_COUNT; i++) {
      const row = rows.nth(i);
      await expect(row).toContainText(/^sim-[a-z]+-01/);
      await expect(row).toContainText('SIMULATED');
      await expect(row).toContainText('Online');
    }
    await expect(page.getByTestId('devices-table').locator('caption')).toHaveText(`Devices (${SEEDED_DEVICE_COUNT})`);
    await expect(page.getByTestId('evidence-legend')).toBeVisible();
    // DEF-003: the shell renders a narrow (< sm) and a wide (≥ sm) pill slot; exactly one must be visible.
    const visiblePill = page.locator('[data-testid="simulation-pill"]:visible');
    await expect(visiblePill).toHaveCount(1);
    await expect(visiblePill).toHaveText('Simulation active');
    await expect(page.getByTestId('simulation-pill-wide')).toBeVisible();

    const readLastSeen = async (): Promise<Record<string, string>> =>
      page.getByTestId('device-row').evaluateAll((trs) =>
        Object.fromEntries(
          trs.map((tr) => [
            tr.querySelector('td')?.textContent?.trim() ?? '',
            tr.querySelector('time')?.getAttribute('datetime') ?? '',
          ]),
        ),
      );
    const first = await readLastSeen();
    expect(Object.values(first).every((v) => v !== '')).toBe(true);
    for (const iso of Object.values(first)) {
      expect(Date.now() - Date.parse(iso), `lastSeen ${iso} fresh`).toBeLessThanOrEqual(15_000);
    }

    // Poll interval is 10 s, heartbeat ≤ 10 s → within 25 s every device's lastSeen must advance.
    await expect
      .poll(
        async () => {
          const now = await readLastSeen();
          return Object.keys(first).every((id) => Date.parse(now[id]) > Date.parse(first[id]));
        },
        { timeout: 25_000, intervals: [2_000] },
      )
      .toBe(true);

    await captureAtWidths(page, 'devices-felix', async () => {
      // ≥ md: table; < md: cards (same five fields) — assert whichever layout is visible.
      await expect(page.locator('[data-testid="evidence-badge"]:visible')).toHaveCount(SEEDED_DEVICE_COUNT);
      await expect(page.locator('[data-testid="evidence-badge"]:visible').first()).toHaveText(/SIMULATED/);
      await expect(page.locator('[data-testid="simulation-pill"]:visible')).toHaveText('Simulation active');
    });
  });

  test('UX-02 / UX-SH-12 / UX-SH-17 / DEF-004: devices at 360, 359 and 320 px — header ≤ 2 rows with pill, cards, no horizontal scroll', async ({
    page,
  }) => {
    await page.goto('/admin/devices');
    await expect(page.getByTestId('device-row')).toHaveCount(SEEDED_DEVICE_COUNT);
    // Evidence first (narrow screenshots are wanted even if a layout assertion below fails).
    await captureAtWidths(
      page,
      'devices-felix',
      async () => {
        await expect(page.getByTestId('devices-cards')).toBeVisible();
        await expect(page.locator('[data-testid="simulation-pill"]:visible')).toHaveText('Simulation active');
      },
      [360, 320],
    );
    for (const width of [360, 359, 320]) {
      await page.setViewportSize({ width, height: 800 });
      await expect(page.getByTestId('devices-cards')).toBeVisible();
      await expect(page.locator('[data-testid="devices-cards"] [data-testid="evidence-badge"]')).toHaveCount(
        SEEDED_DEVICE_COUNT,
      );
      // Shell v1.5 (ITER-04): FM nav has 5 links and wraps below ≈ 600 px → header ≤ 56 + 2 × 48 px + borders.
      await expectNarrowHeaderTwoRows(page, { pill: true, maxHeaderPx: MAX_NARROW_HEADER_PX_FM });
      await expectNoHorizontalScroll(page, `devices-felix @${width}`);

      // DEF-004: document never wider than the window; the visible pill lies fully inside the viewport, unclipped.
      const pill = page.locator('[data-testid="simulation-pill"]:visible');
      const m = await pill.evaluate((el) => {
        const r = el.getBoundingClientRect();
        const label = el.querySelector<HTMLElement>('[data-testid="simulation-pill-label"]')!;
        const compact = el.querySelector<HTMLElement>('[data-testid="simulation-pill-compact"]')!;
        return {
          scrollWidth: document.documentElement.scrollWidth,
          innerWidth: window.innerWidth,
          left: r.left,
          right: r.right,
          pillOverflow: el.scrollWidth - el.clientWidth,
          labelWidth: label.getBoundingClientRect().width,
          labelOverflow: label.scrollWidth - label.clientWidth,
          compactContent: getComputedStyle(compact, '::before').content,
          compactAriaHidden: compact.getAttribute('aria-hidden'),
          text: (el.textContent ?? '').trim(),
        };
      });
      test.info().annotations.push({ type: `pill @${width}`, description: JSON.stringify(m) });
      expect(m.scrollWidth, `scrollWidth ≤ innerWidth @${width}`).toBeLessThanOrEqual(m.innerWidth);
      expect(m.left, `pill left edge inside viewport @${width}`).toBeGreaterThanOrEqual(0);
      expect(m.right, `pill right edge inside viewport @${width}`).toBeLessThanOrEqual(m.innerWidth);
      expect(m.pillOverflow, `pill content not clipped @${width}`).toBeLessThanOrEqual(0);
      expect(m.text, 'DOM text / accessible text stays "Simulation active"').toBe('Simulation active');
      expect(m.compactAriaHidden).toBe('true');
      const compactOn = m.compactContent === '"Simulated"';
      test.info().annotations.push({ type: `pill mode @${width}`, description: compactOn ? 'compact' : 'full' });
      if (width >= 360) {
        // Full visible label "Simulation active" fits; no compact generated text.
        expect(compactOn, `no compact text @${width}`).toBe(false);
      } else if (width <= 320) {
        expect(compactOn, `compact text "Simulated" @${width}`).toBe(true);
      }
      // 321–359 px (e.g. 359): either mode is acceptable as long as it fits (checked above) and is consistent.
      if (compactOn) {
        // Compact: visible "Simulated" (generated, aria-hidden); full label kept visually hidden.
        expect(m.labelWidth, `full label visually hidden (sr-only) @${width}`).toBeLessThanOrEqual(1);
      } else {
        expect(m.compactContent, `no generated text in full mode @${width}`).toMatch(/^(none|normal)$/);
        expect(m.labelWidth, `full label rendered visibly @${width}`).toBeGreaterThan(50);
        await expect(page.getByTestId('simulation-pill-label').filter({ visible: true })).toHaveText('Simulation active');
      }
    }
  });
});
