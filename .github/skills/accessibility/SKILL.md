---
name: accessibility
description: WCAG 2.2 AA procedure for designing, implementing and verifying accessible web UI - semantic HTML first, keyboard operability, focus management on SPA route changes and dialogs, ARIA only when native semantics are insufficient, color contrast (4.5:1 text, 3:1 large text and UI), non-color status indicators, minimum target size (2.5.8), reduced motion, polite and throttled live regions for real-time updates, accessible form errors, and automated checks (axe-core via Playwright or similar) combined with manual keyboard/screen-reader checks. Use when designing or building any UI, adding live/real-time indicators, forms or dialogs, preparing a feature for review or QA, or when an accessibility finding is reported. Automated tools never prove conformance on their own.
argument-hint: <feature ID or component/page>
---

# Accessibility (WCAG 2.2 AA)

## Purpose

Make every feature usable with keyboard, screen readers, zoom, and reduced motion, and provide honest evidence of the level reached. Automated scanners catch only part of the issues, so the procedure combines design rules, implementation rules, automated checks and targeted manual checks. Typical agents: `ux-designer` (specifies), `angular-developer` (implements), `qa-engineer` (verifies), `code-reviewer`.

## When to use

- Designing or implementing any page, component, form, dialog or live indicator.
- Before marking frontend work `READY_FOR_REVIEW`, and in UX review / QA.
- Handling accessibility findings or user complaints.

Do not use for:
- Visual tokens/contrast governance → `design-system` (consumes the contrast rules here).
- Overall UX review verdict → `ux-review` (uses this as one checklist).

## Prerequisites

- UX spec for the feature and the design system (tokens, component a11y contracts).
- Running app (local) with realistic data; a browser with devtools; an automated checker available in the repo (e.g. `@axe-core/playwright`) — if absent, propose adding it to the `qa-engineer`/orchestrator, and do manual checks meanwhile.
- A screen reader for spot checks (NVDA/Narrator on Windows, VoiceOver on macOS/iOS). If none available, report screen-reader checks as `NOT_RUN` with reason.

## Procedure

1. **Semantics first.** Use native elements: `button` for actions, `a href` for navigation, `label`+`input`, `fieldset/legend`, lists, tables with `th`/`scope` for tabular data, landmarks (`header`, `nav`, `main`, `footer`), one `h1` per view and a logical heading order.
2. **Keyboard.** Every interactive element reachable with Tab in visual order, operable with Enter/Space/arrow keys per pattern; no keyboard traps; visible `:focus-visible` indicator (≥ 3:1 against adjacent colors, not obscured by sticky headers — 2.4.11). Provide a skip link to `main`.
3. **SPA route changes.** After navigation, move focus to the new view's `h1` (with `tabindex="-1"`) or main region and update `document.title` (Angular route `title`). Announce only if focus move is not possible.
4. **Dialogs and overlays.** Use a native `dialog` or a tested component (e.g. CDK/aria primitives verified for the repo version): focus moves into the dialog, is contained, Esc closes, focus returns to the trigger; `aria-labelledby` on the dialog.
5. **ARIA only when needed.** No ARIA is better than wrong ARIA. When used (custom widgets), follow the ARIA Authoring Practices pattern completely (role, states, keyboard). Never put `role` on elements that already have it natively; never `aria-hidden` focusable content.
6. **Contrast and color.** Text 4.5:1 (large 3:1), UI components/graphics 3:1 (1.4.11). Status never by color alone (1.4.1): add icon + text (e.g. "Occupied", "Unknown – no sensor data").
7. **Target size.** Pointer targets ≥ 24×24 CSS px or sufficient spacing (2.5.8); larger for touch/kiosk per UX spec. Dragging actions have a single-pointer alternative (2.5.7), e.g. floor-plan selection by list too.
8. **Text and zoom.** Works at 200% zoom and 320 px width without horizontal scroll (reflow 1.4.10); text spacing overrides do not clip content.
9. **Motion.** Honor `prefers-reduced-motion`; nothing flashes > 3 times/s; auto-updating/moving content longer than 5 s can be paused (2.2.2) unless essential.
10. **Live regions for real-time updates.** Use one persistent `aria-live="polite"` region (present in DOM before updates). Announce only user-relevant changes (e.g. "Room 2.14 is now free"), coalesce bursts (e.g. max one announcement per few seconds, summarizing), never announce every telemetry tick. `assertive`/`role="alert"` only for urgent errors.
11. **Forms.** Visible labels; required fields indicated in text; errors identified in text next to the field, linked with `aria-describedby`, `aria-invalid="true"`; on submit failure move focus to the first invalid field or an error summary; don't clear user input; support autocomplete attributes; no redundant re-entry (3.3.7); accessible authentication without cognitive tests (3.3.8).
12. **Images and icons.** Informative images have `alt`; decorative ones `alt=""`/`aria-hidden="true"`; icon-only buttons have an accessible name. Charts provide a text summary or data table.
13. **Automated checks.** Run axe-core (e.g. via Playwright) on each route and key states (loading, error, dialog open), tags `wcag2a, wcag2aa, wcag21aa, wcag22aa`. Zero violations, or each one recorded as a finding.
14. **Manual checks.** Keyboard-only walk-through of each AC flow; screen-reader spot check of the primary flow and live region; 200% zoom/320 px; reduced motion; dark mode contrast.
15. **Report** results per criterion with evidence; state explicitly that automated results do not prove conformance.

## Engineering checklist

- [ ] Landmarks, single `h1`, logical headings; native elements for controls.
- [ ] Full keyboard path, visible unobscured focus, no traps, skip link.
- [ ] Focus moved and title updated on route change; dialogs trap and restore focus.
- [ ] Contrast pairs meet 4.5:1 / 3:1 in all themes; status has non-color cue.
- [ ] Targets ≥ 24×24 CSS px; drag has alternative.
- [ ] Reflow at 320 px / 200% zoom; reduced motion honored.
- [ ] Live region polite, pre-rendered, throttled; no per-tick announcements.
- [ ] Form errors textual, linked, focus managed.
- [ ] axe run on all routes/states: 0 violations or findings recorded.
- [ ] Manual keyboard + screen-reader checks done or `NOT_RUN` with reason.

## Common mistakes

- **`div (click)` as button** → use `button`; it gives focus, keyboard and role for free.
- **Adding `aria-live` to a container that re-renders** → region recreated, nothing announced; keep a persistent region.
- **Announcing every sensor update** → screen reader flooded; summarize and throttle.
- **`outline: none` without replacement** → focus invisible; style `:focus-visible`.
- **Placeholder as label** → disappears on input; visible label.
- **"axe passed, so WCAG compliant"** → automated checks cover a subset; report manual results separately.
- **Focus left on a removed element after navigation** → move focus to new heading.

## Output contract

- Implementation changes by the owning developer; accessibility notes inside the UX spec by `ux-designer`.
- Accessibility results in the reviewer's report: [code-review-report.md](../../../docs/templates/code-review-report.md) or UX review (`ux-review`) or QA test plan/report ([test-plan.md](../../../docs/templates/test-plan.md)) — each criterion checked with `PASSED`/`FAILED`/`NOT_RUN`/`NOT_APPLICABLE`, findings with severity (`BLOCKER`…`SUGGESTION`) and evidence (axe output path, screenshots, screen-reader notes).

## Verification

- Automated: the repo's Playwright/axe test command passes; attach the JSON/HTML report path.
- Manual: recorded keyboard walk-through per AC flow, screen-reader notes, zoom/reflow and reduced-motion screenshots.
- Reviewer re-runs the automated suite and spot-checks one flow by keyboard.

## References

- WCAG 2.2: https://www.w3.org/TR/WCAG22/
- Understanding WCAG 2.2: https://www.w3.org/WAI/WCAG22/Understanding/
- ARIA Authoring Practices Guide: https://www.w3.org/WAI/ARIA/apg/
- axe-core: https://github.com/dequelabs/axe-core
- Playwright accessibility testing: https://playwright.dev/docs/accessibility-testing
- Angular accessibility: https://angular.dev/best-practices/a11y
- WAI-ARIA 1.2 (live region attributes): https://www.w3.org/TR/wai-aria-1.2/
- Repository: [definition-of-done.md](../../../docs/engineering/definition-of-done.md), [quality-gates.md](../../../docs/engineering/quality-gates.md)
