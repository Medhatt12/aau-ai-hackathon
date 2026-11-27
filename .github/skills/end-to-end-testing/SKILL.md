---
name: end-to-end-testing
description: Browser end-to-end testing of critical user journeys derived from acceptance criteria, using the repository's E2E framework (typically Playwright) against the integrated compose stack (Podman) with seeded data and simulator-driven real-time scenarios, role-based locators, state-based waiting, trace/screenshot/video evidence, an accessibility scan hook and CI execution. Use when a feature's critical journey must be verified through the UI, when real-time UI updates must be proven, when Gate E/G evidence is needed, or when an E2E test is flaky.
argument-hint: <FEAT-### or journey name>
---

# End-to-End Testing

## Purpose

Prove that a real user can complete the critical journeys of an increment through the real UI against the integrated stack. E2E tests are few, high-value and stable; they complement, never replace, unit and integration tests.

## When to use

- `qa-engineer` verifies a feature's critical journeys (Gate E) or prepares acceptance evidence (Gate G).
- `angular-developer` adds stable test ids and journey tests for new screens.
- `integration-engineer` runs the E2E suite in `release-validation`.
- Do not use for: edge-case logic (`automated-testing`), API/broker wiring (`integration-testing`), load/latency (`performance-review`).

## Prerequisites

- AC IDs and UX spec (`docs/ux/specs/FEAT-###-<slug>.md`) for the journey.
- E2E framework already in the repo — verify in `package.json`/config. If none exists, propose Playwright via `dependency-management` and an ADR request to `architect`.
- Runnable stack (`podman compose up`) per `container-deployment`; deterministic seed data and simulator scenario files.

## Procedure

1. **Select journeys** from AC: only critical paths (e.g. "book a room → see it on the dashboard", "occupancy changes appear live", "ghost booking released after grace period"). Record `AC ID → spec file → test title`.
2. **Prepare data:** reset and seed via a documented command or test-only API enabled only in test configuration. Each test creates or owns its data; no reliance on previous tests.
3. **Start the stack** with `podman compose --profile simulator up -d` (or the repo's documented command); poll container health and health endpoints (do not rely on `--wait`) before running tests.
4. **Locate elements accessibly:** `getByRole`, `getByLabel`, `getByText` first; `data-testid` (via `getByTestId`) for elements without an accessible name. Never CSS chains or XPath tied to layout.
5. **Wait on UI state, not time:** use web-first assertions (`await expect(locator).toHaveText(...)`) and auto-waiting; never `waitForTimeout`.
6. **Drive real-time flows** with the simulator: publish a named scenario (e.g. `occupancy-rises.yaml`) through the simulator CLI or its control endpoint, then assert the UI reflects it within the AC's latency bound. Label resulting evidence `SIMULATED`.
7. **Hardware runs** (when available) are separate executions labelled `HW-PHYSICAL` or `HW-REMOTE`; never relabel simulator runs.
8. **Capture evidence:** configure trace `on-first-retry` (or `retain-on-failure`), screenshots and video on failure; attach the HTML report for the run.
9. **Accessibility hook:** run an axe scan (e.g. `@axe-core/playwright`) on each journey's key pages; fail on serious/critical violations unless a recorded `DEF-###` exists; hand results to `ux-designer`.
10. **Handle flakiness:** reproduce with `--repeat-each`; fix locators/waits/data. Retries in CI are allowed for diagnosis only — a test passing only on retry is reported as flaky and recorded as `DEF-###`.
11. **Run in CI** headless against the compose stack, upload report/traces as artifacts, and record actual results in the completion or QA report.

## Engineering checklist

- [ ] Each critical AC journey has exactly one focused E2E test, traceable by AC ID.
- [ ] No `waitForTimeout`, no layout-based CSS/XPath selectors.
- [ ] Data reset/seed is deterministic and per-test isolated.
- [ ] Real-time tests driven by simulator scenarios; evidence class stated.
- [ ] Traces/screenshots/videos retained on failure and attached.
- [ ] Accessibility scan executed; violations triaged.
- [ ] Suite runs headless in CI against the compose stack.

## Common mistakes

- Re-testing every validation rule through the browser → keep E2E to journeys; push edge cases down.
- Tests sharing a logged-in state and data that leak between tests → isolated storage state and data per test.
- `page.waitForTimeout(3000)` for SignalR updates → assert with `expect(...).toHaveText` and a bounded timeout.
- Selectors like `div > span:nth-child(3)` → role/label/test-id locators.
- Presenting simulator-driven runs as hardware validation → label `SIMULATED`.
- Raising retries until green → fix the cause; record flaky tests as defects.
- Running against `ng serve` with mocked APIs and calling it E2E → run against the integrated stack.

## Output contract

- E2E specs in the repo's E2E folder; simulator scenario files under the simulator's scenario folder.
- Results in the QA report `QA-<FEAT>` / test plan ([test-plan.md](../../../docs/templates/test-plan.md)): per journey `PASSED` | `FAILED` | `NOT_RUN` | `BLOCKED`, evidence class, report/trace artifact path or CI run link.
- Flaky or failing journeys recorded as `DEF-###` ([defect-report.md](../../../docs/templates/defect-report.md)).

## Verification

- `npx playwright test` (or the repo script) passes locally against a fresh `podman compose up`.
- `npx playwright test --repeat-each=5` on new tests shows no intermittent failures.
- CI run shows the E2E job green with uploaded report artifacts.

## References

- https://playwright.dev/docs/intro
- https://playwright.dev/docs/locators
- https://playwright.dev/docs/best-practices
- https://playwright.dev/docs/accessibility-testing
- https://docs.podman.io/en/latest/markdown/podman-compose.1.html
- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gates E and G
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes
