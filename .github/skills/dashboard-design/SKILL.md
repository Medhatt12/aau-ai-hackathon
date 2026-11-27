---
name: dashboard-design
description: Procedure for designing real-time operational and analytics dashboards - define audiences and the decisions each dashboard supports, specify KPIs (formula, unit, source, aggregation, freshness, owner), choose charts by question, show data freshness and staleness, label estimated vs measured vs simulated values, avoid vanity metrics and chart junk, design drill-down, throttle live updates, handle empty and partial data, and keep sustainability metrics honest with stated baselines and assumptions. Use when designing or changing a dashboard, KPI tile, chart, analytics or sustainability report view, or when stakeholders question a metric's meaning or correctness. Not for general screen flows (use ui-ux-design) or push transport (use real-time-communication).
argument-hint: <feature ID or dashboard name>
---

# Dashboard Design (Operational and Analytics)

## Purpose

Design dashboards that answer specific questions and trigger correct decisions, with every number traceable to a definition and a source. Real-time and sustainability dashboards are especially prone to misleading users (stale values shown as live, estimates shown as measurements), so this procedure forces freshness and provenance into the design. Typical agents: `ux-designer` (owner), `product-owner` (KPI meaning and targets), `architect`/`dotnet-developer` (data availability), `angular-developer`, `qa-engineer`.

## When to use

- New or changed dashboard, KPI tile, chart or report view (e.g. SpacePulse facility occupancy dashboard, energy/sustainability analytics, EcoPoints leaderboard).
- Disputes about what a metric means or why two views disagree.

Do not use for:
- General screen flows/states → `ui-ux-design` (use together).
- Transport and update protocol → `real-time-communication`.
- Tokens/status colors → `design-system`.

## Prerequisites

- Feature spec with stories and business rules; personas.
- Data contracts and the data model (which fields exist, at what granularity and latency).
- If a KPI's formula or baseline is undefined: ask the `product-owner`; do not invent targets. Record as `[NEEDS DECISION]` in the spec.

## Procedure

1. **Audience and decisions.** For each audience (e.g. facility manager, employee, sustainability lead) list 3–5 questions and the decision/action each answer drives. Remove any widget not tied to a question.
2. **Operational vs analytical.** Operational (now, act within minutes): current state, alerts, exceptions first. Analytical (trends, periods): comparisons, distributions, targets. Do not mix both on one screen without clear separation.
3. **KPI specification table.** For each KPI: name, question answered, formula, unit, numerator/denominator source (contract field), aggregation and time window, filters (org, building, floor), freshness (update interval, max acceptable age), value class (`measured` | `estimated` | `simulated`), target/threshold and who set it, owner. Use the template in [references/kpi-specification.md](references/kpi-specification.md).
4. **Chart selection by question.** Single current value → number tile with comparison and trend sparkline; change over time → line; comparison across categories → sorted horizontal bar; part-to-whole with ≤ 5 parts → stacked bar (avoid pie for more); distribution → histogram/box; spatial occupancy → floor plan heat/status map with list alternative. Axis starts at zero for bars; label units; direct-label series instead of legends where possible.
5. **Freshness and staleness.** Every live region shows "updated <relative time>" and switches to a stale treatment when age > max acceptable age; sensor-less or offline sources show "unknown", never zero or last value as current.
6. **Provenance labels.** Estimated values (e.g. energy saved, CO₂ avoided) are labeled "Estimated", with an info affordance explaining method, baseline and assumptions; simulated data is labeled "Simulated" whenever displayed. Never present an estimate with false precision (round meaningfully, show ranges where known).
7. **Avoid vanity metrics and junk.** Prefer rates and ratios that drive action (e.g. no-show rate, auto-released hours) over raw cumulative counts that only grow. No 3D, no decorative gradients in data, no dual axes unless essential and clearly labeled, limit colors to semantic meaning.
8. **Layout and hierarchy.** Most important question top-left (or top on mobile); alerts/exceptions above the fold; consistent time-range and filter controls at the top, applied to all widgets with the active filter visible.
9. **Drill-down.** Each aggregate links to the next level (org → building → floor → room → event list) preserving filters; breadcrumbs back. Totals at each level reconcile with the children.
10. **Update behavior.** Throttle visual updates (e.g. ≤ 1/s per tile, batched); animate value changes subtly or not at all with reduced motion; never reorder lists on every update while a user interacts; pause live updates while a user inspects a tooltip/drill-down if reordering would disorient.
11. **Empty and partial data.** Explain why (no data yet, filter too narrow, sensor offline) and show coverage ("12 of 15 rooms reporting"). Partial periods are marked (current day incomplete).
12. **Accessibility.** Text summary or data table for each chart, non-color encodings, keyboard-accessible tooltips, polite throttled announcements for critical changes only (see `accessibility`).
13. **Sustainability honesty.** State baseline (what the saving is compared to), method, assumptions and uncertainty; separate measured consumption from estimated savings; no gamified totals that double-count.
14. **Document** in the feature's UX spec and validate KPIs with the `product-owner`.

## Engineering checklist

- [ ] Every widget maps to a named audience question.
- [ ] Every KPI has formula, unit, source field, window, freshness, value class, owner.
- [ ] Chart type matches the question; bars start at zero; units labeled.
- [ ] Live regions show last-updated and a stale/unknown state.
- [ ] Estimated and simulated values labeled with method/baseline accessible.
- [ ] Drill-down levels reconcile; filters preserved and visible.
- [ ] Update throttling and reduced-motion behavior specified.
- [ ] Empty/partial/coverage states specified.
- [ ] Text alternative for every chart.

## Common mistakes

- **"Total CO₂ saved" counter that only grows** → show rate vs baseline per period, labeled estimated.
- **Offline sensor shown as 0 % occupancy** → unknown state with coverage indicator.
- **KPI defined only by its label** → write the formula; two developers will otherwise compute it differently.
- **Live tiles repaint every message** → throttle and batch.
- **Pie chart with 9 slices** → sorted bar.
- **Thresholds/targets invented by design** → obtain from product-owner and cite.

## Output contract

- Dashboard section within `docs/ux/specs/FEAT-###-<slug>.md` using [ux-specification.md](../../../docs/templates/ux-specification.md): audiences/questions, KPI table (per [references/kpi-specification.md](references/kpi-specification.md)), wireframes per breakpoint, chart choices with rationale, freshness/provenance rules, drill-down map, states, update behavior.
- KPI definitions needing a decision raised to the orchestrator as `DEC-###` candidates; data gaps raised to the `architect`.

## Verification

- Each KPI recomputed by hand from a small sample dataset matches the displayed value (QA test case).
- Simulate source outage: tiles switch to stale/unknown within the max acceptable age.
- Product-owner confirms each KPI definition and target (recorded).
- Accessibility check per `accessibility`; UX review per `ux-review`.

## References

- WCAG 2.2: https://www.w3.org/TR/WCAG22/
- Understanding non-text contrast (1.4.11): https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast
- W3C WAI complex images (charts): https://www.w3.org/WAI/tutorials/images/complex/
- Supporting file: [references/kpi-specification.md](references/kpi-specification.md)
- Repository: [ux-specification.md](../../../docs/templates/ux-specification.md), [feature-specification.md](../../../docs/templates/feature-specification.md)
