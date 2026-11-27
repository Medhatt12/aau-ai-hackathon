---
name: backlog-management
description: Maintains the product backlog as a traceable epic -> feature -> story hierarchy with stable IDs (EPIC-###, FEAT-###, US-###), prioritizes it with explicit value/effort/risk/dependency scoring (WSJF-lite plus MoSCoW) and deterministic tie-breakers, runs refinement, and keeps traceability from vision to feature to story to acceptance criteria to verification evidence. Use when creating or restructuring docs/product/backlog.md, when prioritizing or re-prioritizing features, when refining items toward Definition of Ready, when the orchestrator needs the next ready items for an iteration, or when syncing backlog status with delivery state. Do not use for writing individual stories/AC (user-story-writing) or defining release scope (mvp-definition).
argument-hint: "[create | prioritize | refine | sync] [optional item IDs]"
---

# Backlog Management

## Purpose

Keep one authoritative, ordered backlog that every agent can trust: each item has a stable ID, a parent, a priority justified by visible scores, and a trace to its evidence. This skill also covers feature prioritization so ordering decisions are reproducible rather than opinion-driven.

## When to use

- Creating `docs/product/backlog.md` after discovery, or restructuring an inconsistent backlog.
- Prioritizing or re-prioritizing features after new information (risk materialized, hardware unavailable, stakeholder feedback).
- Refining items to meet [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md) before iteration planning.
- Synchronizing item status with orchestrator reports (`VERIFIED`, `ACCEPTED`, `DONE`).

Do not use for: writing story text or AC (`user-story-writing`), choosing the first release cut (`mvp-definition`), accepting an increment (`product-acceptance`).

## Prerequisites

- `docs/product/vision.md` and `roadmap.md` (from `product-discovery`). If missing, stop and run discovery or record an explicit assumption with the orchestrator.
- Current delivery state from `docs/delivery/CURRENT_STATE.md` (read-only for this skill).
- Architect input on technical dependencies and risk; orchestrator input on capacity.

## Procedure

1. **Structure the hierarchy.** `EPIC-###` (outcome from roadmap) -> `FEAT-###` (user-visible capability, fits in one iteration) -> `US-###` (vertical slice, fits in one task set). Every child references exactly one parent. Never renumber; retire items as `SUPERSEDED by <id>` or `REMOVED (<reason>)`.
2. **Write the backlog table** in `docs/product/backlog.md` (one row per feature, stories nested or linked): ID, title, parent, MoSCoW, scores, WSJF-lite, status, spec link, dependencies, evidence link.
3. **Score each feature** (1, 2, 3, 5, 8 scale, relative within the backlog):
   - Business value (user/stakeholder impact, metric moved)
   - Time criticality (demo date, dependency for others)
   - Risk reduction / opportunity enablement (retires a technical or product unknown)
   - Effort (size estimate agreed with the implementing agents)
   - **WSJF-lite = (value + time criticality + risk reduction) / effort**, rounded to one decimal.
4. **Assign MoSCoW** within the current release: `MUST` (release fails without it), `SHOULD`, `COULD`, `WONT (this release)`. MUSTs must fit within ~60% of capacity to leave room for defects and integration.
5. **Order the backlog**: MoSCoW class first, then WSJF-lite descending, then tie-breakers in this fixed order:
   1. Item that unblocks other items (more dependents first).
   2. Item that retires the highest-severity open `RISK-###`.
   3. Item verifiable with available evidence (`HW-PHYSICAL`/`SIMULATED` ready) before items awaiting hardware.
   4. Lower effort first.
   5. Lower ID first (deterministic).
6. **Respect dependencies.** An item cannot be ranked above an unfinished hard dependency; mark it `BLOCKED by <id>` instead of reordering silently.
7. **Refine** the top items until they meet Definition of Ready: spec at `docs/product/features/FEAT-###-<slug>.md`, stories with AC (`user-story-writing`), UX/contract dependencies identified, open questions resolved or logged as `DEC-###`.
8. **Maintain traceability** per feature: vision goal -> `EPIC` -> `FEAT` -> `US` -> `US-###-AC<n>` -> test IDs / report IDs (`QA-FEAT-###`, `INT-...`) -> acceptance record.
9. **Sync status** only from orchestrator-provided reports; record the report ID that justifies each status change. Never set `VERIFIED`, `ACCEPTED` or `DONE` yourself without that evidence.
10. **Log changes**: every re-prioritization adds a dated changelog line with reason and affected IDs.

## Engineering checklist

- [ ] Every story has a feature parent; every feature has an epic parent.
- [ ] No ID reused, renumbered or deleted; retired items carry a reason.
- [ ] Each feature shows all four scores, WSJF-lite and MoSCoW.
- [ ] MUST items fit within agreed capacity (with explicit buffer).
- [ ] Ordering follows the documented tie-breakers; no unexplained manual overrides.
- [ ] Items selected for the next iteration meet Definition of Ready.
- [ ] Every `VERIFIED`/`ACCEPTED`/`DONE` status cites a report ID.
- [ ] Changelog entry exists for every priority change.

## Common mistakes

- **Everything is MUST** -> if MUSTs exceed capacity, the release is already failed; renegotiate with stakeholders.
- **Technical tasks as stories** ("set up EF Core") -> fold into the first vertical slice that needs it or track as orchestrator tasks.
- **Priority by loudest voice** -> change scores with a written reason, then let the formula reorder.
- **Hidden dependencies** -> record `depends on FEAT-###` and contract IDs; let the architect confirm.
- **Status drift** (backlog says DONE, delivery state says IN_PROGRESS) -> delivery state wins; correct the backlog and note it.
- **Huge features** -> split until each fits one iteration (see `user-story-writing` splitting techniques).

## Output contract

- `docs/product/backlog.md` (product-owner only): epics table, ordered features table (columns above), story index, traceability matrix, changelog.
- `docs/product/features/FEAT-###-<slug>.md` using [feature-specification.md](../../../docs/templates/feature-specification.md).
- Statuses use the protocol vocabulary: `NOT_STARTED`, `IN_PROGRESS`, `READY_FOR_REVIEW`, `CHANGES_REQUIRED`, `VERIFIED`, `ACCEPTED`, `BLOCKED`, `DONE`.
- Completion report to the orchestrator listing the top-N ready items in order, with scores.

## Verification

- Recompute WSJF-lite for three random features; values and order match the table.
- Pick one `ACCEPTED` story; follow its trace to AC, test evidence and acceptance record without gaps.
- Search the repository for each feature ID; specs and backlog agree on title and status.
- Orchestrator confirms the top items satisfy Definition of Ready before Gate A.

## References

- Scaled Agile WSJF: https://scaledagileframework.com/wsjf/
- Repository: [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md), [definition-of-done.md](../../../docs/engineering/definition-of-done.md), [quality-gates.md](../../../docs/engineering/quality-gates.md), [iteration-plan.md](../../../docs/templates/iteration-plan.md), [user-story.md](../../../docs/templates/user-story.md)
- Related skills: [product-discovery](../product-discovery/SKILL.md), [user-story-writing](../user-story-writing/SKILL.md), [mvp-definition](../mvp-definition/SKILL.md)
