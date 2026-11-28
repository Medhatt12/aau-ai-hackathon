import { test as base, expect, type BrowserContext, type Page } from '@playwright/test';

/**
 * SEC-T07-02 / CR-T07-01 (ITER-01): every E2E test FAILS on any Content-Security-Policy violation.
 *
 * Sources collected per test:
 *  - `securitypolicyviolation` DOM events (init script in every page of the guarded context, reported back
 *    through an exposed binding — works in Chromium and Firefox);
 *  - console messages of type error/warning that mention the Content Security Policy (Chromium logs
 *    "Refused to … because it violates the following Content Security Policy directive …").
 *
 * The auto fixture guards the default `context`. Tests that open extra contexts (e.g. a second user) must
 * call `guardContext(ctx)` so those pages are covered too. Violations are asserted after the test body.
 * Use ONLY `test`/`expect` from this module in specs (never import `test` from @playwright/test directly).
 */

interface CspState {
  readonly violations: string[];
}

let current: CspState | null = null;
const CSP_CONSOLE = /content[\s-]security[\s-]policy/i;

function watchPage(page: Page, state: CspState): void {
  page.on('console', (msg) => {
    if ((msg.type() === 'error' || msg.type() === 'warning') && CSP_CONSOLE.test(msg.text())) {
      state.violations.push(`console(${msg.type()}) ${page.url()}: ${msg.text()}`);
    }
  });
}

async function attach(context: BrowserContext, state: CspState): Promise<void> {
  await context.exposeBinding('__spReportCspViolation', (source, detail: string) => {
    state.violations.push(`event ${source.page?.url() ?? ''}: ${detail}`);
  });
  await context.addInitScript(() => {
    document.addEventListener(
      'securitypolicyviolation',
      (e) => {
        const report = (window as unknown as { __spReportCspViolation?: (d: string) => void }).__spReportCspViolation;
        report?.(
          JSON.stringify({
            directive: e.violatedDirective,
            effective: e.effectiveDirective,
            blocked: e.blockedURI,
            source: e.sourceFile,
            line: e.lineNumber,
            sample: e.sample,
            disposition: e.disposition,
          }),
        );
      },
      true,
    );
  });
  context.pages().forEach((p) => watchPage(p, state));
  context.on('page', (p) => watchPage(p, state));
}

/** Guards an additional browser context (second user etc.) for the running test. */
export async function guardContext(context: BrowserContext): Promise<void> {
  if (!current) throw new Error('guardContext() called outside a guarded test');
  await attach(context, current);
}

export const test = base.extend<{ cspViolations: string[] }>({
  /** Auto fixture: guards the default context; tests may request it to inspect the collected list. */
  cspViolations: [
    async ({ context }, use, testInfo) => {
      const state: CspState = { violations: [] };
      current = state;
      await attach(context, state);
      await use(state.violations);
      // Let in-flight binding calls land before asserting.
      await new Promise((r) => setTimeout(r, 250));
      current = null;
      testInfo.annotations.push({ type: 'CSP violations', description: String(state.violations.length) });
      expect(state.violations, 'Content-Security-Policy violations during the test').toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
