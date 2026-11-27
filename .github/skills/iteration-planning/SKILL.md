---
name: iteration-planning
description: Plan the next iteration as the smallest set of integrated, demonstrable vertical slices with the highest value - capacity and risk aware, dependency ordered, with an explicit demo goal, gate plan, regression scope and stretch items. Use when the orchestrator and product-owner select the next increment, re-plan after a blocker, or adapt the illustrative MVP roadmap to available time and verified hardware capabilities.
argument-hint: "[ITER-## or time box, e.g. '6 hours']"
---

# Iteration planning

## Purpose

Choose what to build next so that every iteration ends with a working, integrated, accepted product increment — never with a pile of partially finished layers.

## When to use

- Starting a new iteration or re-planning after a scope or capability change.
- After product initialization to pick Iteration 0/1 content.
- Do not use for: refining individual stories (use `user-story-writing`), executing the iteration (use `feature-delivery`).

## Prerequisites

- Prioritized backlog (`docs/product/backlog.md`) from the product-owner.
- [CURRENT_STATE.md](../../../docs/delivery/CURRENT_STATE.md), last delivery report, open defects and risks.
- Time box and available agents/tools; verified hardware capabilities (`docs/hardware/capabilities.md` if it exists).
- Illustrative roadmap: [iterative-mvp-roadmap.md](../../../docs/product/iterative-mvp-roadmap.md).

## Procedure

1. **Assess the baseline.** What is `ACCEPTED`/`DONE`? What regressed? Which defects are `CRITICAL`/`MAJOR`? Fixing broken accepted functionality outranks new scope.
2. **Define the iteration goal** in one sentence describing an observable demo, e.g. "A user books a room and sees it become unavailable to others in real time."
3. **Ask the product-owner** (delegate) for the top candidates with value rationale and the MVP cut line.
4. **Slice vertically.** For each candidate, list the layers needed (UI, API, domain, persistence, device/simulator, tests). Reject candidates that cannot be demonstrated end-to-end within the box; split them.
5. **Check readiness.** Each selected story satisfies the [Definition of Ready](../../../docs/engineering/definition-of-ready.md) or has a readiness task first (contract, UX spec, capability spike).
6. **Estimate and fit capacity.** Use relative size (S/M/L) and keep ~20–30% buffer for review loops and integration. In hackathon profile, plan integration checkpoints at least every few hours.
7. **Order by dependencies.** Contract and enabler tasks first; then parallel slices with non-overlapping ownership; then integration and demo prep.
8. **Plan verification.** Per story: tests, reviewers, gates applicable, evidence class (simulated vs physical) and the regression set that must stay green.
9. **Identify risks** (`RISK-###`) and fallbacks (e.g. simulator if hardware is unavailable — labeled `SIMULATED`).
10. **Mark stretch items** explicitly; they start only after committed items reach `VERIFIED`.
11. **Write** `docs/delivery/iterations/ITER-##.md` using [iteration-plan.md](../../../docs/templates/iteration-plan.md); update `CURRENT_STATE.md`; get product-owner confirmation; get human confirmation if scope changed significantly.

## Engineering checklist

- [ ] One-sentence demo goal that a non-engineer can observe.
- [ ] Every committed item is a vertical slice or a clearly labeled enabler with executable verification.
- [ ] Previously accepted critical workflows listed in the regression scope.
- [ ] No more than one high-uncertainty item without a fallback.
- [ ] Buffer reserved for review/correction and integration.
- [ ] Dependencies and parallelizable tasks identified with file ownership.
- [ ] Hardware-dependent items have a simulated fallback and evidence labeling.

## Common mistakes

- Planning "backend iteration" then "frontend iteration" → plan slices.
- Overcommitting to show many features → fewer, integrated, accepted slices beat many half-done ones.
- Deferring integration to the final iteration → integrate every iteration.
- Ignoring open critical defects → they come first.
- Treating the illustrative roadmap as a commitment → re-plan with the PO based on evidence.

## Output contract

- `docs/delivery/iterations/ITER-##.md` with goal, committed stories, stretch, tasks with owners and dependencies, gate plan, regression scope, risks, demo plan.
- `CURRENT_STATE.md` updated: current iteration, active feature, next action.

## Verification

- The product-owner confirmed priorities (recorded verdict or `DEC-###`).
- Each committed story links to AC IDs.
- The plan's demo goal maps to at least one E2E scenario in the test plan.

## References

- [iteration-plan template](../../../docs/templates/iteration-plan.md)
- [delivery-modes.md](../../../docs/engineering/delivery-modes.md)
- [feature-delivery skill](../feature-delivery/SKILL.md)
