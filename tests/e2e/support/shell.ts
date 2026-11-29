import { expect, type Page } from '@playwright/test';

/** Spec v1.1 (UX-02): header below `sm` is ≤ 2 rows, total height ≤ 112 px (56 + 48 + borders). */
export const MAX_NARROW_HEADER_PX = 112;
/**
 * Shell v1.5 (ITER-04 delta, "Header height"): FacilityManager below ≈ 600 px = brand row 56 + nav 2 × 48 px
 * (5th link "Sustainability" wraps to a second nav line) + borders.
 */
export const MAX_NARROW_HEADER_PX_FM = 56 + 2 * 48 + 2;

/**
 * UX-02 / UX-SH-12 / UX-SH-17 at narrow widths (< 640 px):
 * - header (banner landmark) height ≤ 112 px,
 * - row 1 = brand, user block, Sign out share one row (vertical centres overlap the brand's box),
 * - row 2 = nav row, starting below row 1; the simulation pill (if shown) is in <main>, not in the header (v1.3),
 * - "Sign out" button is a single line (height ≤ 48 px) and ≥ 44 × 44 px.
 * (Horizontal scroll is checked separately: expectNoHorizontalScroll.)
 */
export async function expectNarrowHeaderTwoRows(
  page: Page,
  opts: { pill: boolean; maxHeaderPx?: number },
): Promise<void> {
  const maxHeaderPx = opts.maxHeaderPx ?? MAX_NARROW_HEADER_PX;
  const header = page.getByRole('banner');
  const brand = header.getByRole('link', { name: 'SpacePulse' });
  const user = page.getByTestId('user-block');
  const signOut = header.getByRole('button', { name: 'Sign out' });
  const navRow = page.getByTestId('nav-row');

  const hb = await header.boundingBox();
  const bb = await brand.boundingBox();
  const ub = await user.boundingBox();
  const sb = await signOut.boundingBox();
  const nb = await navRow.boundingBox();
  expect(hb && bb && ub && sb && nb, 'header parts rendered').toBeTruthy();
  if (!hb || !bb || !ub || !sb || !nb) return;

  expect(hb.height, `header height ${hb.height}px ≤ ${maxHeaderPx}px`).toBeLessThanOrEqual(maxHeaderPx);

  const centre = (b: { y: number; height: number }) => b.y + b.height / 2;
  for (const [label, b] of [
    ['user block', ub],
    ['Sign out', sb],
  ] as const) {
    expect(centre(b), `${label} on row 1 (centre within brand box)`).toBeGreaterThanOrEqual(bb.y);
    expect(centre(b), `${label} on row 1 (centre within brand box)`).toBeLessThanOrEqual(bb.y + bb.height);
  }
  expect(nb.y, 'nav row starts below row 1').toBeGreaterThanOrEqual(bb.y + bb.height - 1);
  expect(nb.y + nb.height, 'nav row is the last row inside the header').toBeLessThanOrEqual(hb.y + hb.height + 1);

  expect(sb.height, 'Sign out is single-line').toBeLessThanOrEqual(48);
  expect(sb.height, 'Sign out target ≥ 44 px high').toBeGreaterThanOrEqual(44);
  expect(sb.width, 'Sign out target ≥ 44 px wide').toBeGreaterThanOrEqual(44);

  // Shell spec v1.3 / UX-08 (ITER-01): below `sm` the SimulationPill moved out of the header nav row into a
  // right-aligned strip at the top of <main> (`simulation-pill-narrow`). Header keeps no visible pill.
  const visiblePill = page.locator('[data-testid="simulation-pill"]:visible');
  await expect(header.locator('[data-testid="simulation-pill"]:visible')).toHaveCount(0);
  if (opts.pill) {
    await expect(visiblePill).toHaveCount(1);
    await expect(page.getByRole('main').getByTestId('simulation-pill-narrow').getByTestId('simulation-pill')).toBeVisible();
  } else {
    await expect(visiblePill).toHaveCount(0);
  }
}

/**
 * UX-08 / UXR-FEAT-002-c1 Q2 (narrow widths): role label never truncated (`scrollWidth ≤ clientWidth`),
 * Sign out accessible name "Sign out", all main-nav links on one line (same top).
 */
export async function expectUx08Header(page: Page, roleLabel: string, navLabels: readonly string[]): Promise<void> {
  const user = page.getByTestId('user-block');
  const role = user.locator('span', { hasText: roleLabel }).last();
  await expect(role).toHaveText(roleLabel);
  const m = await role.evaluate((el) => ({ sw: el.scrollWidth, cw: el.clientWidth }));
  expect(m.sw, `role "${roleLabel}" not truncated (scrollWidth ${m.sw} ≤ clientWidth ${m.cw})`).toBeLessThanOrEqual(m.cw);
  await expect(page.getByRole('banner').getByRole('button', { name: 'Sign out', exact: true })).toBeVisible();
  const nav = page.getByRole('navigation', { name: 'Main' });
  const tops: number[] = [];
  for (const label of navLabels) {
    const box = await nav.getByRole('link', { name: label, exact: true }).boundingBox();
    expect(box, `nav link ${label} rendered`).toBeTruthy();
    tops.push(Math.round(box?.y ?? -1));
    expect((box?.x ?? 0) + (box?.width ?? 0), `nav link ${label} inside viewport`).toBeLessThanOrEqual(
      page.viewportSize()?.width ?? 0,
    );
  }
  expect(new Set(tops).size, `nav links on one line (tops ${tops.join(', ')})`).toBe(1);
}

/** UX-SH-12 / spec §Responsive: no horizontal scroll (reflow at 320 px). Lists offending elements on failure. */
export async function expectNoHorizontalScroll(page: Page, label: string): Promise<void> {
  const r = await page.evaluate(() => {
    const vw = document.documentElement.clientWidth;
    const offenders = Array.from(document.querySelectorAll<HTMLElement>('body *'))
      .filter((e) => {
        const b = e.getBoundingClientRect();
        return b.width > 0 && b.right > vw + 0.5;
      })
      .map((e) => e.getAttribute('data-testid') ?? e.tagName.toLowerCase())
      .slice(0, 6);
    return { overflow: document.documentElement.scrollWidth - vw, offenders };
  });
  expect(r.overflow, `${label}: horizontal overflow px (offenders: ${r.offenders.join(', ') || 'none'})`).toBeLessThanOrEqual(0);
}
