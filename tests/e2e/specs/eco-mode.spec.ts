import type { Locator, Page } from '@playwright/test';
import { expect, guardContext, test } from '../support/fixtures';
import { axeSeriousOrCritical } from '../support/axe';
import { FELIX, storageStateFor } from '../support/env';
import { captureAtWidths } from '../support/evidence';
import { DEVICE_ROOMS, Panel, PANEL_URL, ROOM_NAME, type DeviceRoom } from '../support/panel';

/**
 * ITER-04 QA (ITER-04-T06) — FEAT-007 US-020 / US-021 demo-observable AC on the integrated stack (D items).
 * Demo timers: Eco vacant delay D = 60 s, Eco re-switch M = 60 s (BR-014, PO-DEC-ITER04-5).
 * The simulator control panel (FEAT-014, http://127.0.0.1:8090) drives occupancy / device state.
 * Serial: the tests build on each other's room state; afterAll restores every device room to Vacant + Online.
 * All evidence is SIMULATED.
 */
test.describe.configure({ mode: 'serial', timeout: 300_000 });
test.use({ storageState: storageStateFor(FELIX) });

const ECO_CONFIRMED = 'Eco (confirmed)';
const COMFORT_CONFIRMED = 'Comfort (confirmed)';
const COMFORT_OFFLINE = 'Comfort — Unconfirmed (device offline)';
const FOOTER = 'Eco after 1 min vacant · Eco re-switch ≥ 1 min (demo setting)';

let panel: Panel;

const tile = (page: Page, name: string): Locator =>
  page.getByTestId('room-tile').filter({ has: page.getByRole('heading', { level: 3, name, exact: true }) });
const modeText = (page: Page, room: DeviceRoom | 'atlas'): Locator =>
  tile(page, ROOM_NAME[room]).getByTestId('tile-mode').getByTestId('mode-text');
const modeReason = (page: Page, room: DeviceRoom): Locator =>
  tile(page, ROOM_NAME[room]).getByTestId('tile-mode').getByTestId('mode-reason');

/** Waits for `text` on the room's Mode row and returns the elapsed ms since `t0`. */
async function waitMode(page: Page, room: DeviceRoom, text: string | RegExp, t0: number, timeout: number): Promise<number> {
  await expect(modeText(page, room)).toHaveText(text, { timeout });
  return Date.now() - t0;
}

function note(type: string, description: string): void {
  test.info().annotations.push({ type, description });
}

async function openBoard(page: Page): Promise<void> {
  await page.goto('/live');
  await expect(page.getByRole('heading', { level: 1, name: 'Live status' })).toBeVisible();
  await expect(page.getByTestId('room-tile')).toHaveCount(7);
}

interface ApiEnergy {
  mode: string;
  state: string;
  unconfirmedReason: string | null;
  reason: string;
}
async function apiEnergy(page: Page, roomId: string): Promise<ApiEnergy | null> {
  const res = await page.request.get('/api/v1/rooms/status');
  expect(res.status()).toBe(200);
  const body = (await res.json()) as { rooms: { roomId: string; energy?: ApiEnergy | null }[] };
  return body.rooms.find((r) => r.roomId === roomId)?.energy ?? null;
}

test.beforeAll(async () => {
  panel = await Panel.open();
  await panel.resetAll();
});

test.afterAll(async () => {
  await panel.resetAll();
  await panel.dispose();
});

test('US-020-AC1/AC7/AC9/AC10 + US-021-AC1 (D): all 6 device rooms reach "Eco (confirmed)", panel indicator Eco, Atlas "—", SIMULATED label, demo footer, reason', async ({
  page,
}) => {
  const t0 = Date.now();
  await openBoard(page);
  // After a (re)start all rooms are Comfort first, then Eco after D = 60 s continuous vacancy (+ ≤ 15 s rule, + ack).
  for (const room of DEVICE_ROOMS) {
    const ms = await waitMode(page, room, ECO_CONFIRMED, t0, 180_000);
    note(`AC1 ${room} Eco (confirmed) seen after board open (ms)`, String(ms));
  }
  for (const room of DEVICE_ROOMS) {
    const mode = tile(page, ROOM_NAME[room]).getByTestId('tile-mode');
    await expect(mode).toHaveAttribute('data-mode-state', 'Confirmed');
    await expect(mode.getByTestId('mode-text')).toHaveAttribute('data-mode-icon', 'leaf');
    await expect(mode, `${room}: Mode row carries SIMULATED (AC7)`).toContainText('SIMULATED');
    await expect(modeReason(page, room), `${room}: reason (AC10)`).toHaveText('Reason: Vacant ≥ 1 min, no booking soon');
  }
  // Atlas (no device): "—" visually, "No indicator" for AT, no evidence badge on the Mode row (AC7, UX-ES-01 / W1).
  const atlasMode = tile(page, 'Atlas').getByTestId('tile-mode');
  await expect(atlasMode).toHaveAttribute('data-mode-state', 'none');
  await expect(atlasMode.locator('[aria-hidden="true"]', { hasText: '—' })).toBeVisible();
  await expect(atlasMode.locator('.sr-only')).toHaveText('No indicator');
  await expect(atlasMode).not.toContainText('SIMULATED');
  expect(await apiEnergy(page, 'atlas'), 'Atlas: no energy/mode in R4').toBeNull();

  // AC9: demo timer footer.
  await expect(page.getByTestId('eco-timers-footer')).toHaveText(FOOTER);

  // Panel side (AC1 "panel card shows Indicator: Eco"): API state of the simulated indicator.
  const rooms = await panel.rooms();
  for (const room of DEVICE_ROOMS) {
    expect(rooms.find((r) => r.roomId === room)?.indicator, `${room}: simulated indicator`).toBe('eco');
  }

  await captureAtWidths(page, 'live-eco-felix', async () => {
    await expect(modeText(page, 'orion')).toHaveText(ECO_CONFIRMED);
  }, [1280, 360]);
});

test('US-020-AC2 + US-021-AC1 (D): Orion Occupied → "Comfort (confirmed)" fast, reason Occupied, panel indicator Comfort', async ({
  page,
}) => {
  await openBoard(page);
  await expect(modeText(page, 'orion')).toHaveText(ECO_CONFIRMED);
  const t0 = Date.now();
  await panel.set('orion', { occupancy: 'occupied' });
  await expect(tile(page, 'Orion').getByTestId('tile-occupancy')).toContainText(/Occupied/i, { timeout: 10_000 });
  const tOcc = Date.now() - t0;
  const ms = await waitMode(page, 'orion', COMFORT_CONFIRMED, t0, 15_000);
  note('AC2 Orion: panel POST → board Occupied (ms)', String(tOcc));
  note('AC2 Orion: panel POST → board "Comfort (confirmed)" (ms)', String(ms));
  // FEAT-007 success metric: Occupied → Comfort (confirmed) ≤ 5 s + ack (≤ 8 s total).
  expect(ms, 'Occupied → Comfort (confirmed) ≤ 8 s total (≤ 5 s rule + ack)').toBeLessThanOrEqual(8_000);
  await expect(modeReason(page, 'orion')).toHaveText('Reason: Occupied');
  await expect(modeText(page, 'orion')).toHaveAttribute('data-mode-icon', 'thermometer');
  expect((await panel.room('orion')).indicator).toBe('comfort');
});

test('US-020-AC4 (D): Vega Unknown → "Comfort (confirmed)" within ≤ 5 s of board Unknown, reason fail-safe, never Eco while Unknown', async ({
  page,
}) => {
  await openBoard(page);
  await expect(modeText(page, 'vega')).toHaveText(ECO_CONFIRMED);
  const t0 = Date.now();
  await panel.set('vega', { occupancy: 'unknown' });
  await expect(tile(page, 'Vega').getByTestId('tile-occupancy')).toContainText(/Unknown/i, { timeout: 10_000 });
  const tUnknown = Date.now();
  await expect(modeText(page, 'vega')).toHaveText(/^\s*Comfort/, { timeout: 10_000 });
  const comfortAfterUnknown = Date.now() - tUnknown;
  const ms = await waitMode(page, 'vega', COMFORT_CONFIRMED, t0, 15_000);
  note('AC4 Vega: board Unknown → board Comfort* (ms)', String(comfortAfterUnknown));
  note('AC4 Vega: panel POST → "Comfort (confirmed)" (ms)', String(ms));
  expect(comfortAfterUnknown, 'Comfort within ≤ 5 s of board Unknown').toBeLessThanOrEqual(5_000);
  await expect(modeReason(page, 'vega')).toHaveText('Reason: Sensor unknown (fail-safe)');
  // Never Eco while Unknown: sample R4 for 70 s (> D = 60 s, > M = 60 s) — mode must stay Comfort.
  const seen = new Set<string>();
  const end = Date.now() + 70_000;
  while (Date.now() < end) {
    const e = await apiEnergy(page, 'vega');
    seen.add(`${e?.mode}/${e?.state}/${e?.reason}`);
    expect(e?.mode, 'Vega never Eco while Unknown').toBe('Comfort');
    await page.waitForTimeout(2_000);
  }
  note('AC4 Vega states seen while Unknown (70 s)', [...seen].join(', '));
  await expect(modeText(page, 'vega')).toHaveText(COMFORT_CONFIRMED);
});

test('US-021-AC3 (D): Polaris Offline (graceful) → "Comfort — Unconfirmed (device offline)" ≤ 5 s of Unknown, alert icon, never confirmed; axe on /live', async ({
  page,
}) => {
  await openBoard(page);
  await expect(modeText(page, 'polaris')).toHaveText(ECO_CONFIRMED);
  const t0 = Date.now();
  await panel.set('polaris', { device: 'offline_graceful' });
  await expect(tile(page, 'Polaris').getByTestId('tile-occupancy')).toContainText(/Unknown/i, { timeout: 15_000 });
  const tUnknown = Date.now();
  const ms = await waitMode(page, 'polaris', COMFORT_OFFLINE, t0, 15_000);
  const afterUnknown = Date.now() - tUnknown;
  note('US-021-AC3 Polaris: panel POST → board Unknown (ms)', String(tUnknown - t0));
  note('US-021-AC3 Polaris: panel POST → "Comfort — Unconfirmed (device offline)" (ms)', String(ms));
  expect(afterUnknown, 'Unconfirmed (device offline) within ≤ 5 s of board Unknown').toBeLessThanOrEqual(5_000);
  await expect(modeText(page, 'polaris')).toHaveAttribute('data-mode-icon', 'circle-alert');
  await expect(tile(page, 'Polaris').getByTestId('tile-mode')).toHaveAttribute('data-mode-state', 'Unconfirmed');
  // The offline device neither executes nor acks: the simulated indicator keeps its last mode (Eco).
  expect((await panel.room('polaris')).indicator, 'offline device did not execute Comfort').toBe('eco');
  // Stays Unconfirmed — never "confirmed" while offline (10 s observation).
  await page.waitForTimeout(10_000);
  await expect(modeText(page, 'polaris')).toHaveText(COMFORT_OFFLINE);
  const e = await apiEnergy(page, 'polaris');
  expect(e).toMatchObject({ mode: 'Comfort', state: 'Unconfirmed', unconfirmedReason: 'DeviceOffline' });

  // UX W8: axe on /live with modes incl. Comfort (Occupied), fail-safe and Unconfirmed.
  await captureAtWidths(page, 'live-transitions-felix', async () => {
    await expect(modeText(page, 'polaris')).toHaveText(COMFORT_OFFLINE);
  }, [1280, 360]);
  expect.soft(await axeSeriousOrCritical(page, 'live-modes-felix'), 'axe serious/critical on /live').toEqual([]);
});

test('US-021-AC3/PO-DEC-ITER04-7 (D): Cygnus Offline (silent) → Comfort — Unconfirmed after stale detection, never confirmed', async ({
  page,
}) => {
  await openBoard(page);
  await expect(modeText(page, 'cygnus')).toHaveText(ECO_CONFIRMED);
  const t0 = Date.now();
  await panel.set('cygnus', { device: 'offline_silent' });
  // Silent: backend sees stale occupancy / device offline after ~30 s; either reason is acceptable (PO-DEC-ITER04-7).
  const ms = await waitMode(page, 'cygnus', /^\s*Comfort — Unconfirmed \((device offline|no acknowledgement)\)\s*$/, t0, 75_000);
  const text = (await modeText(page, 'cygnus').textContent())?.trim() ?? '';
  note('Cygnus silent offline: panel POST → board mode (ms)', String(ms));
  note('Cygnus silent offline: shown text', text);
  expect((await panel.room('cygnus')).indicator, 'silent-offline device did not execute Comfort').toBe('eco');
  await page.waitForTimeout(5_000);
  await expect(modeText(page, 'cygnus')).not.toContainText('confirmed)');
  await expect(modeText(page, 'cygnus')).toHaveText(/^\s*Comfort — Unconfirmed/);
});

test('US-021-AC6 (D): Polaris and Cygnus back Online → resync "Comfort (confirmed)" ≤ 10 s, panel indicator Comfort', async ({
  page,
}) => {
  await openBoard(page);
  for (const room of ['polaris', 'cygnus'] as const) {
    const t0 = Date.now();
    await panel.set(room, { device: 'online' });
    const ms = await waitMode(page, room, COMFORT_CONFIRMED, t0, 20_000);
    note(`US-021-AC6 ${room}: panel Online → "Comfort (confirmed)" (ms)`, String(ms));
    expect(ms, `${room}: resync confirmed ≤ 10 s after Online`).toBeLessThanOrEqual(10_000);
    expect((await panel.room(room)).indicator).toBe('comfort');
  }
});

test('US-020-AC4 (vacancy clock) + AC1 (D): after Vacant again the full D elapses before Eco; all 6 rooms back to "Eco (confirmed)"', async ({
  page,
}) => {
  await openBoard(page);
  const t0 = Date.now();
  await panel.set('orion', { occupancy: 'vacant' });
  await panel.set('vega', { occupancy: 'vacant' });
  // VacantWaiting reason copy (UX-I4-01 fixed copy).
  await expect(modeReason(page, 'orion')).toHaveText('Reason: Vacant — Eco after 1 min vacant', { timeout: 10_000 });
  // Before D (60 s) has elapsed: still Comfort.
  await page.waitForTimeout(Math.max(0, 45_000 - (Date.now() - t0)));
  for (const room of ['orion', 'vega'] as const) {
    await expect(modeText(page, room), `${room} still Comfort at +45 s (D not reached)`).toHaveText(COMFORT_CONFIRMED);
  }
  for (const room of DEVICE_ROOMS) {
    const ms = await waitMode(page, room, ECO_CONFIRMED, t0, 120_000);
    note(`AC1 ${room}: Vacant/Online → "Eco (confirmed)" (ms since Orion/Vega Vacant)`, String(ms));
  }
  const orionMs = await waitMode(page, 'orion', ECO_CONFIRMED, t0, 1_000);
  expect(orionMs, 'Orion Eco not before D = 60 s').toBeGreaterThanOrEqual(55_000);
  expect(orionMs, 'Orion Eco by D + 20 s (demo AC1)').toBeLessThanOrEqual(85_000);
});

test('W10 / UX-I4-08 (D): simulator control panel card shows the simulated indicator text', async ({ browser }) => {
  // Own context: the project-wide extra header `Origin: <app>` would make the panel reject its own GETs (SR-PNL).
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 }, extraHTTPHeaders: {} });
  await guardContext(ctx);
  const page = await ctx.newPage();
  await page.goto(PANEL_URL);
  const body = page.locator('body');
  await expect(body).toContainText(/Indicator:\s*Eco/, { timeout: 15_000 });
  const lines = (await body.innerText()).split('\n').filter((l) => /Indicator/.test(l));
  note('panel indicator lines', lines.slice(0, 6).join(' | '));
  await captureAtWidths(page, 'panel-indicator', async () => {
    await expect(body).toContainText(/Indicator/);
  }, [1280]);
  await ctx.close();
});
