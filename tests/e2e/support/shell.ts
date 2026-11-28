import { expect, type Page } from '@playwright/test';

/** Spec v1.1 (UX-02): header below `sm` is ≤ 2 rows, total height ≤ 112 px (56 + 48 + borders). */
export const MAX_NARROW_HEADER_PX = 112;

/**
 * UX-02 / UX-SH-12 / UX-SH-17 at narrow widths (< 640 px):
 * - header (banner landmark) height ≤ 112 px,
 * - row 1 = brand, user block, Sign out share one row (vertical centres overlap the brand's box),
 * - row 2 = nav row, starting below row 1; if the simulation pill is shown it is inside the nav row,
 * - "Sign out" button is a single line (height ≤ 48 px) and ≥ 44 × 44 px.
 * (Horizontal scroll is checked separately: expectNoHorizontalScroll.)
 */
export async function expectNarrowHeaderTwoRows(page: Page, opts: { pill: boolean }): Promise<void> {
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

  expect(hb.height, `header height ${hb.height}px ≤ ${MAX_NARROW_HEADER_PX}px`).toBeLessThanOrEqual(MAX_NARROW_HEADER_PX);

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

  const visiblePill = page.locator('[data-testid="simulation-pill"]:visible');
  if (opts.pill) {
    await expect(visiblePill).toHaveCount(1);
    await expect(navRow.locator('[data-testid="simulation-pill"]')).toBeVisible();
  } else {
    await expect(visiblePill).toHaveCount(0);
  }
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
