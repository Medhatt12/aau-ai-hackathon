import * as fs from 'node:fs';
import * as path from 'node:path';
import AxeBuilder from '@axe-core/playwright';
import { test, type Page } from '@playwright/test';
import { EVIDENCE_DIR } from './env';

/**
 * Accessibility scan (WCAG 2.x A/AA tags) — REPORT ONLY: violations are written to
 * docs/quality/evidence/ITER-00/axe-<name>.json and listed in the QA report; the scan never fails a test.
 * Returns the number of violated rules so callers can annotate.
 */
export const AXE_TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'];

export async function axeScan(page: Page, name: string): Promise<number> {
  return (await runAxe(page, name)).length;
}

/**
 * ITER-01 (UXR-FEAT-002-c1 Q4): same scan + JSON evidence, returns the rule ids with impact serious/critical.
 * Callers assert with `expect.soft(…).toEqual([])` so every state is still scanned and recorded.
 */
export async function axeSeriousOrCritical(page: Page, name: string): Promise<string[]> {
  const summary = await runAxe(page, name);
  return summary.filter((v) => v.impact === 'serious' || v.impact === 'critical').map((v) => `${v.id} (${v.impact})`);
}

async function runAxe(page: Page, name: string) {
  // Route fade-in animations lower opacity mid-transition and cause false colour-contrast hits — let them finish.
  await page.waitForFunction(() => document.getAnimations().every((a) => a.playState !== 'running'));
  const result = await new AxeBuilder({ page }).withTags(AXE_TAGS).analyze();
  const summary = result.violations.map((v) => ({
    id: v.id,
    impact: v.impact,
    help: v.help,
    nodes: v.nodes.length,
    targets: v.nodes.slice(0, 5).map((n) => n.target.join(' ')),
  }));
  fs.mkdirSync(EVIDENCE_DIR, { recursive: true });
  fs.writeFileSync(
    path.join(EVIDENCE_DIR, `axe-${name}.json`),
    JSON.stringify({ page: name, url: new URL(page.url()).pathname, tags: AXE_TAGS, violations: summary }, null, 2) +
      '\n',
  );
  test.info().annotations.push({ type: `axe ${name}`, description: `${summary.length} violation rule(s)` });
  return summary;
}
