import * as fs from 'node:fs';
import * as path from 'node:path';
import type { Page } from '@playwright/test';
import { EVIDENCE_DIR } from './env';

export const WIDTHS: readonly number[] = [1280, 360];

/**
 * Saves full-page screenshots (default 1280 px and 360 px) to docs/quality/evidence/ITER-00/<name>-<width>.png.
 * `ready(width)` is awaited after each resize so the responsive layout has settled (and may assert per width).
 * Password fields are masked defensively even though tests never show a real password in clear text.
 */
export async function captureAtWidths(
  page: Page,
  name: string,
  ready: (width: number) => Promise<void>,
  widths: readonly number[] = WIDTHS,
): Promise<string[]> {
  fs.mkdirSync(EVIDENCE_DIR, { recursive: true });
  const files: string[] = [];
  for (const width of widths) {
    await page.setViewportSize({ width, height: 800 });
    await ready(width);
    const file = path.join(EVIDENCE_DIR, `${name}-${width}.png`);
    await page.screenshot({ path: file, fullPage: true, mask: [page.locator('input[type="password"]')] });
    files.push(file);
  }
  await page.setViewportSize({ width: 1280, height: 800 });
  return files;
}
