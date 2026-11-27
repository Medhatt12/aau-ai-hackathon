---
name: ui-ux-design
description: Product design procedure from feature specification to an approved UX specification - personas and goals, user journey maps and task flows (Mermaid), information architecture, low-fidelity wireframes (Markdown/ASCII/Mermaid or HTML prototypes on request), responsive mobile-first layouts including kiosk/room-display form factors and touch targets, visual direction, motion principles with reduced-motion support, and complete loading/empty/error/offline/stale states. Consolidates user-journey design and responsive design. Use when a feature needs UX before implementation, when creating or updating docs/ux/specs/FEAT-###-<slug>.md or journeys, when designing for a new device/form factor, or when developers report missing states or ambiguous interactions. Not for token/component governance (use design-system) or reviewing built UI (use ux-review).
argument-hint: <feature ID, e.g. FEAT-014>
---

# UI/UX Design (Journeys, Responsive Layout, UX Specification)

## Purpose

Turn a feature specification into a UX specification developers can implement without guessing: who does what, in which context, on which device, through which states. The spec is the contract that `ux-review` later checks against. Typical agents: `ux-designer` (owner), `product-owner` (requirements), `angular-developer` (consumer), `architect` (data/contract feasibility).

## When to use

- A feature reaches design in its iteration, or Definition of Ready requires a UX spec.
- New journey or form factor (phone, desktop, wall-mounted room display/kiosk).
- Implementation reveals undefined states or interactions.

Do not use for:
- Tokens, components, naming → `design-system`. Dashboards/KPIs → `dashboard-design` (in addition).
- Accessibility audit → `accessibility` (this skill applies its rules while designing).
- Reviewing implemented UI → `ux-review`.

## Prerequisites

- Feature spec `docs/product/features/FEAT-###-<slug>.md` with stories and AC IDs; personas in `docs/product/`.
- `docs/ux/design-system.md`; existing journeys in `docs/ux/`.
- API/real-time contracts (to know which data and latencies exist).
- Optional organization design system (e.g. Infineon Design System via its MCP server): verify it is configured and reachable first; if unavailable, state that and use the repository design system only. Never claim alignment you did not verify.
- Missing or contradictory requirements: list questions for the `product-owner`; record assumptions explicitly in the spec under "Assumptions".

## Procedure

1. **Frame.** For each story: persona, goal, context (where, device, time pressure, attention level), success signal. Example: an employee at a room door with 5 seconds to check in on a room display.
2. **Journey map.** Stages → actions → touchpoints → thoughts/pain points → opportunities. Keep it a table; link to AC IDs.
3. **Task flows.** Mermaid `flowchart` per critical task including decision points, failures and recoveries (conflict, timeout, permission denied, device offline).
4. **Information architecture.** Navigation placement, page hierarchy, what is primary vs secondary on each screen; name screens consistently with routes.
5. **Responsive strategy (mobile-first).** Define layouts per breakpoint from the design system (small → medium → large → display/kiosk). For each: layout pattern (stack, list-detail, split, grid), what collapses/hides, and content priority. Kiosk/room display: viewing distance (large type, high contrast), no hover, touch targets ≥ 44×44 CSS px recommended (minimum 24×24 per WCAG 2.5.8), auto-return to idle, no personal data persisting on screen.
6. **Wireframes.** Low fidelity in Markdown/ASCII blocks or Mermaid per screen and breakpoint; HTML prototype only when requested. Annotate each element with data source (contract field) and behavior.
7. **States matrix.** For every data region: loading (skeleton), empty (reason + next action), error (plain-language cause + recovery), partial, offline/disconnected, stale (last-updated), permission denied, success confirmation. Real-time values must define "unknown" distinctly — never default to a positive/available state.
8. **Interaction details.** Validation timing and messages, confirmation vs undo for destructive actions, optimistic updates and their rollback, focus destination after actions, keyboard path.
9. **Visual direction.** Calm, information-dense where needed, using only design-system tokens; communicate intelligence and sustainability through clarity (clear status, honest estimates, meaningful trends), not decoration. One primary action per view; status color always paired with icon/text.
10. **Motion.** Purposeful only (state change, spatial continuity, attention to a real-time change); durations/easings from tokens; respect `prefers-reduced-motion` (replace with fade/instant); no looping animation for ambient data.
11. **Copy.** Short, specific labels; error messages say what happened and what to do; consistent terminology with the glossary.
12. **Write the spec** using the template and link every section to AC IDs. Hand off to `angular-developer` via the orchestrator.

## Engineering checklist

- [ ] Every story/AC ID appears in at least one flow and screen.
- [ ] Each task flow includes failure and recovery paths.
- [ ] Layout defined for every supported breakpoint and form factor in scope.
- [ ] States matrix complete for every data region, including unknown/stale for live data.
- [ ] Only existing tokens/components used, or new ones requested via `design-system`.
- [ ] Touch targets, contrast and non-color cues specified (see `accessibility`).
- [ ] Reduced-motion behavior specified for every animation.
- [ ] Assumptions and open questions listed with owner.

## Common mistakes

- **Designing only the happy path** → developers invent error/empty states inconsistently; specify all states.
- **Desktop-first then "squeeze"** → design the smallest viewport first.
- **Hover-dependent controls on touch/kiosk** → always-visible affordances.
- **Gray "unknown" that looks like "free"** → distinct pattern + label.
- **Decorative charts/animations to "look smart"** → every element must answer a user question.
- **Wireframes without data mapping** → annotate contract fields; flag missing data to the architect.
- **Claiming design-system alignment without checking** → verify via its docs/MCP or say not verified.

## Output contract

- `docs/ux/specs/FEAT-###-<slug>.md` using [ux-specification.md](../../../docs/templates/ux-specification.md): personas/context, journey, flows (Mermaid), IA, wireframes per breakpoint, states matrix, interactions, motion, copy, accessibility notes, assumptions, AC traceability.
- Shared journeys in `docs/ux/` (e.g. `docs/ux/journeys/<slug>.md`) when reused across features.
- Spec status reported to the orchestrator in a completion report ([completion-report.md](../../../docs/templates/completion-report.md)); only `ux-designer` writes `docs/ux/**`.

## Verification

- Walk every AC through the flows; each one has a screen and state.
- Render Mermaid diagrams (preview) to ensure they parse.
- Peer check with `product-owner` (behavior) and `angular-developer` (feasibility, data availability); record outcome.
- Spec meets the UX items in [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md).

## References

- WCAG 2.2: https://www.w3.org/TR/WCAG22/
- Mermaid flowcharts: https://mermaid.js.org/syntax/flowchart.html
- MDN media queries: https://developer.mozilla.org/docs/Web/CSS/CSS_media_queries/Using_media_queries
- MDN prefers-reduced-motion: https://developer.mozilla.org/docs/Web/CSS/@media/prefers-reduced-motion
- Tailwind responsive design: https://tailwindcss.com/docs/responsive-design
- Repository: [ux-specification.md](../../../docs/templates/ux-specification.md), [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md), [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
