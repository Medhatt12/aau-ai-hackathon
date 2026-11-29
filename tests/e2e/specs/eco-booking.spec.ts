import type { Locator, Page } from '@playwright/test';
import { expect, test } from '../support/fixtures';
import { Api, cleanupBookings, clock, viennaMinutes, viennaToday } from '../support/booking';
import { EMMA, FELIX, storageStateFor } from '../support/env';
import { Panel } from '../support/panel';

/**
 * ITER-04 QA (ITER-04-T06) — booking-dependent demo AC of FEAT-007 / FEAT-008. These need a bookable slot
 * (07:00–22:00 Europe/Vienna) that starts now or within L = 15 min, so they SKIP outside 07:15–20:45.
 * Demo timers: D = 60 s, M = 60 s, L = 15 min, grace = 60 s (PO-DEC-ITER02-3 / PO-DEC-ITER04-5).
 *  - US-020-AC3(a) + AC10 "Booking at …": Emma books Vega for the next 15-min slot → Vega "Comfort (confirmed)" ≤ 20 s.
 *  - US-020-AC3(b) + AC5 + US-023-AC4 (demo): Emma books Lyra for the current slot (60 min), Lyra stays Vacant →
 *    "Booked now" Comfort → auto-release (grace 60 s) → Lyra "Eco (confirmed)" ≤ 15 s after release (Vacant ≥ D);
 *    dashboard room-hours recovered rises by (original end − release time) ± 0.01 h.
 */
test.describe.configure({ mode: 'serial', timeout: 420_000 });
test.use({ storageState: storageStateFor(FELIX) });

const inBookableWindow = (): boolean => {
  const m = viennaMinutes();
  return m >= 7 * 60 + 15 && m <= 20 * 60 + 45;
};

let emma: Api;
let felix: Api;
let panel: Panel;

const modeOf = (page: Page, name: string): Locator =>
  page
    .getByTestId('room-tile')
    .filter({ has: page.getByRole('heading', { level: 3, name, exact: true }) })
    .getByTestId('tile-mode');

function note(type: string, description: string): void {
  test.info().annotations.push({ type, description });
}

test.beforeAll(async () => {
  emma = await Api.as(EMMA);
  felix = await Api.as(FELIX);
  panel = await Panel.open();
});

test.afterAll(async () => {
  const log = await cleanupBookings();
  if (log.length) note('cleanup', log.join('; '));
  await panel?.resetAll();
  await emma?.dispose();
  await felix?.dispose();
  await panel?.dispose();
});

test('US-020-AC3(a) + AC10 (D): Emma books Vega (in Eco) for the next 15-min slot → "Comfort (confirmed)" ≤ 20 s, reason "Booking at HH:MM"', async ({
  page,
}) => {
  test.skip(!inBookableWindow(), 'Outside 07:15–20:45 Europe/Vienna: no bookable slot within L = 15 min');
  await panel.resetAll();
  await page.goto('/live');
  await expect(modeOf(page, 'Vega').getByTestId('mode-text')).toHaveText('Eco (confirmed)', { timeout: 180_000 });
  const start = Math.ceil((viennaMinutes() + 1) / 15) * 15; // next quarter (≤ 15 min ahead)
  const date = viennaToday();
  const t0 = Date.now();
  const b = await emma.book('vega', date, clock(start), clock(start + 15), 1);
  expect(b.status, b.text).toBe(201);
  await expect(modeOf(page, 'Vega').getByTestId('mode-text')).toHaveText('Comfort (confirmed)', { timeout: 25_000 });
  const ms = Date.now() - t0;
  note('AC3(a) Vega: booking created → "Comfort (confirmed)" (ms)', String(ms));
  expect(ms, '≤ 20 s after the booking was created').toBeLessThanOrEqual(20_000);
  await expect(modeOf(page, 'Vega').getByTestId('mode-reason')).toHaveText(`Reason: Booking at ${clock(start)}`);
  const c = await emma.cancel(b.body.bookingId);
  expect(c.status, c.text).toBe(200);
});

test('US-020-AC3(b)/AC5 + US-023-AC4 (D): current-slot booking holds Comfort ("Booked now"); auto-release → Lyra Eco ≤ 15 s; room-hours recovered rises', async ({
  page,
}) => {
  test.skip(!inBookableWindow(), 'Outside 07:15–20:45 Europe/Vienna: no current bookable slot');
  await panel.resetAll();
  const before = await felix.ctx.get('/api/v1/sustainability/today');
  expect(before.status()).toBe(200);
  const rh0 = ((await before.json()) as { roomHoursRecovered: { hours: number; releasedBookings: number } })
    .roomHoursRecovered;

  await page.goto('/live');
  await expect(modeOf(page, 'Lyra').getByTestId('mode-text')).toHaveText('Eco (confirmed)', { timeout: 180_000 });
  const cur = Math.floor(viennaMinutes() / 15) * 15;
  const date = viennaToday();
  const b = await emma.book('lyra', date, clock(cur), clock(cur + 60), 1);
  expect(b.status, b.text).toBe(201);
  // AC3(b): booking in progress holds Comfort even while Vacant.
  await expect(modeOf(page, 'Lyra').getByTestId('mode-text')).toHaveText('Comfort (confirmed)', { timeout: 20_000 });
  await expect(modeOf(page, 'Lyra').getByTestId('mode-reason')).toHaveText('Reason: Booked now');

  // Auto-release (grace 60 s from creation, US-011) — poll the booking.
  let released: { status: string; effectiveEndUtc: string; endUtc: string } | null = null;
  await expect
    .poll(
      async () => {
        const r = await emma.get(b.body.bookingId);
        released = r.body as unknown as typeof released;
        return r.body.status;
      },
      { timeout: 240_000, intervals: [2_000] },
    )
    .toBe('AutoReleased');
  const tRelease = Date.now();
  await expect(modeOf(page, 'Lyra').getByTestId('mode-text')).toHaveText('Eco (confirmed)', { timeout: 30_000 });
  const ecoMs = Date.now() - tRelease;
  note('AC5 Lyra: release observed → "Eco (confirmed)" (ms, poll granularity 2 s)', String(ecoMs));
  expect(ecoMs, 'Eco within ≤ 15 s of release (+ ≤ 2 s poll + ack)').toBeLessThanOrEqual(20_000);

  const r = released as unknown as { effectiveEndUtc: string; endUtc: string };
  const expectedGain = (Date.parse(r.endUtc) - Date.parse(r.effectiveEndUtc)) / 3_600_000;
  const after = await felix.ctx.get('/api/v1/sustainability/today');
  const rh1 = ((await after.json()) as { roomHoursRecovered: { hours: number; releasedBookings: number } })
    .roomHoursRecovered;
  note('US-023-AC4 room-hours', `${rh0.hours} h (${rh0.releasedBookings}) → ${rh1.hours} h (${rh1.releasedBookings}); expected +${expectedGain}`);
  expect(Math.abs(rh1.hours - rh0.hours - expectedGain)).toBeLessThanOrEqual(0.01);
  expect(rh1.releasedBookings).toBe(rh0.releasedBookings + 1);
  await page.goto('/sustainability');
  await expect(page.getByTestId('kpi-room-hours').getByTestId('kpi-value')).toHaveText(
    new RegExp(`^\\s*${rh1.hours.toFixed(2).replace('.', '\\.')} h\\s*$`),
  );
});
