---
name: ux-review
description: Procedure for the ux-designer to review implemented UI against the approved UX specification and design system - run the app or inspect screenshots and Playwright traces, check layout, tokens, all states (loading/empty/error/offline/stale), responsiveness and form factors, accessibility, copy and motion, record evidence-backed findings with severities BLOCKER to SUGGESTION and IDs UXR-<FEAT>-c<cycle>-F##, and issue a verdict APPROVED, CHANGES_REQUIRED or BLOCKED. The reviewer never edits production code. Use when a frontend feature or fix is READY_FOR_REVIEW, when re-reviewing after a correction cycle, or when the orchestrator requests a UX gate check. Not for writing the UX spec (use ui-ux-design).
argument-hint: <feature ID and cycle, e.g. FEAT-014 c1>
---

# UX Review of Implemented UI

## Purpose

Independently verify that what was built matches the approved UX specification and design system, with evidence, so UX quality is gated like code quality. The reviewer reports; the owning developer fixes through the correction loop. Typical agents: `ux-designer` (reviewer), `angular-developer` (receives findings), `orchestrator` (files report, enforces gate), `qa-engineer` (shares evidence).

## When to use

- Frontend work for a feature reaches `READY_FOR_REVIEW`.
- Re-review after corrections (cycle `c2`, `c3`).
- Orchestrator requests the UX part of a quality gate.

Do not use for:
- Creating/updating the spec → `ui-ux-design`; design-system changes → `design-system`.
- Code quality review → `code-review`; functional verification → `qa-engineer` (e.g. `end-to-end-testing`).

## Prerequisites

- Approved spec `docs/ux/specs/FEAT-###-<slug>.md`, `docs/ux/design-system.md`.
- The developer's completion report (changed files, state screenshots) and the diff (`git diff <base>...HEAD -- <frontend paths>`).
- Ability to run the app locally (start guide in `docs/integration/`) with real backend or a labeled simulator; or Playwright screenshots/traces if running is impossible (state this limitation in the report).
- Previous UX review report for re-reviews (all open findings).

## Procedure

1. **Set up.** Identify feature, cycle number (`c1` first review; increment per correction cycle), commit/branch reviewed. Start the app per the integration guide; note environment and data source (real, `SIMULATED`).
2. **Re-review first (cycles ≥ 2).** Check every previously open `BLOCKER`/`CRITICAL`/`MAJOR`/`MINOR` finding: mark `RESOLVED` with evidence or keep open. Then review the new diff.
3. **Walk each AC flow** from the spec on the primary form factor; capture a screenshot per step and note deviations.
4. **Layout and hierarchy.** Compare against wireframes: content priority, alignment, spacing, primary action prominence.
5. **Tokens and components.** Inspect computed styles/devtools and the diff: no raw colors/spacing outside tokens, correct semantic roles, existing components reused, status visuals (e.g. free/occupied/unknown) match design-system semantics.
6. **States.** Force each state from the states matrix: loading (throttle network), empty (empty data), error (stop backend or invalid request), disconnected/stale (drop real-time connection), permission denied, success. Each must match the spec.
7. **Responsiveness.** Check every breakpoint and form factor in scope (phone, tablet, desktop, room display/kiosk), 320 px reflow and 200 % zoom, touch target sizes.
8. **Accessibility.** Apply the `accessibility` checklist: keyboard path, focus visibility and management, contrast, non-color cues, live region behavior, automated axe run.
9. **Copy.** Labels, errors, empty states match spec wording and glossary; estimated/simulated labels present where required.
10. **Motion.** Durations/easing per tokens; `prefers-reduced-motion` emulated → reduced behavior.
11. **Record findings.** One finding per issue: ID `UXR-<FEAT>-c<cycle>-F##` (e.g. `UXR-FEAT-014-c1-F03`), severity, spec reference (section/AC ID), observed vs expected, evidence path, suggested direction (not code). Severity guide:
    - `BLOCKER`: flow cannot be completed, or misleading state (unknown shown as free, stale shown as live).
    - `CRITICAL`: WCAG AA failure on a primary flow, missing error/empty state on a primary flow.
    - `MAJOR`: spec deviation users will notice (wrong hierarchy, missing breakpoint, off-token colors).
    - `MINOR`: small visual/copy inconsistencies.
    - `SUGGESTION`: improvements beyond the spec (preferences go here).
12. **Verdict.** `APPROVED` only if no open `BLOCKER`/`CRITICAL`/`MAJOR` and all `MINOR` either fixed or proposed as deferrals with owner. `CHANGES_REQUIRED` otherwise. `BLOCKED` if review cannot be performed (app does not start, spec missing/unapproved) — state the blocker and owner.
13. **Spec gaps.** If the implementation reveals a spec ambiguity, record it as a finding against the spec (owner `ux-designer`) instead of penalizing the developer, and update the spec separately via `ui-ux-design`.
14. **Return the report** to the orchestrator. After cycle 3 still failing, the orchestrator escalates; do not start a fourth cycle.

## Engineering checklist

- [ ] Cycle number correct; previous findings each re-checked.
- [ ] Every AC flow walked with screenshot evidence.
- [ ] Every state in the matrix forced and checked.
- [ ] All in-scope breakpoints/form factors checked, incl. 320 px and 200 % zoom.
- [ ] Accessibility checklist executed; axe output attached.
- [ ] Every finding has ID, severity, spec reference, evidence path.
- [ ] Verdict consistent with severity rules.
- [ ] No production code edited by the reviewer.

## Common mistakes

- **Reviewing the developer's screenshots only** → run the app or use traces; screenshots omit states.
- **Fixing CSS "quickly" yourself** → reviewers never fix; file a finding.
- **Personal taste as `MAJOR`** → if not in spec/design system/WCAG, it is a `SUGGESTION`.
- **Findings without evidence** → attach screenshot/trace path and steps.
- **Approving with an open `MAJOR` "to save time"** → not allowed; `CHANGES_REQUIRED`.
- **Skipping disconnected/stale states for live views** → force a connection drop every time.

## Output contract

- Report `UXR-<FEAT>-c<cycle>` using [code-review-report.md](../../../docs/templates/code-review-report.md) structure adapted for UX (scope, environment, checklist results `PASSED`/`FAILED`/`NOT_RUN`/`NOT_APPLICABLE`, findings table, verdict `APPROVED`/`CHANGES_REQUIRED`/`BLOCKED`), returned to the orchestrator, which files it under `docs/delivery/reports/`.
- Evidence (screenshots, traces, axe JSON) stored under `docs/delivery/reports/evidence/UXR-<FEAT>-c<cycle>/` by the orchestrator or referenced by path in the report.
- Spec updates, if needed, done separately in `docs/ux/specs/` by `ux-designer`.

## Verification

- Another reviewer (or the orchestrator) can reproduce each finding from its steps and evidence.
- Report contains: feature, cycle, commit, environment/data class, every AC flow, every state, verdict consistent with open severities.
- `git status` shows no reviewer changes to production code.

## References

- WCAG 2.2: https://www.w3.org/TR/WCAG22/
- Playwright screenshots: https://playwright.dev/docs/screenshots
- Playwright trace viewer: https://playwright.dev/docs/trace-viewer
- Chrome DevTools rendering emulation: https://developer.chrome.com/docs/devtools/rendering/emulate-css
- Repository: [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md), [quality-gates.md](../../../docs/engineering/quality-gates.md), [ux-specification.md](../../../docs/templates/ux-specification.md), [code-review-report.md](../../../docs/templates/code-review-report.md)
