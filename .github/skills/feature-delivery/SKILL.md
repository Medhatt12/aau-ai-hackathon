---
name: feature-delivery
description: Mandatory 10-phase workflow for delivering a feature or user story as integrated vertical slices - product readiness, architecture readiness, UX readiness, implementation planning, implementation, independent review with bounded correction loops, QA, integration validation, product acceptance and iteration closure, enforcing quality gates A-G. Use when the orchestrator delivers a new feature, a user story, or any cross-component change.
argument-hint: "[FEAT-### or US-### or short feature description]"
---

# Feature delivery

## Purpose

Deliver product functionality as working, integrated, independently verified and accepted increments. The workflow prevents single-layer "done" claims, self-approval and unbounded review loops, while scaling down for small changes.

## When to use

- Delivering a feature (`FEAT-###`) or story (`US-###`) end to end.
- Any change spanning more than one component or requiring acceptance.
- Do not use for: a defect fix (use `defect-resolution`), choosing what to build next (use `iteration-planning`), release-level validation (use `release-validation`).

## Prerequisites

- [CURRENT_STATE.md](../../../docs/delivery/CURRENT_STATE.md) read; feature exists in `docs/product/backlog.md` or the request is clear enough for the product-owner to specify it.
- Delivery mode chosen per [delivery-modes.md](../../../docs/engineering/delivery-modes.md) (lightweight / standard / critical) with rationale recorded.
- Load `agent-orchestration` for delegation and state rules.

## Procedure

Each phase lists the delegate, the output, and the gate. Skip a phase only if the delivery mode allows it, and record `NOT_APPLICABLE` + reason.

1. **Product readiness** → `product-owner` (skills `user-story-writing`, `mvp-definition`).
   Output: feature spec with business objective, target user, stories, AC, business rules, priority, MVP boundary, out of scope, dependencies, success metrics. **Gate A** per [quality-gates.md](../../../docs/engineering/quality-gates.md) and the [Definition of Ready](../../../docs/engineering/definition-of-ready.md).
2. **Architecture readiness** → `architect` when new modules, contracts, data structures, security boundaries or devices are involved; otherwise the orchestrator records "conforms to existing architecture" with the ADRs/contracts relied upon.
   Output: approach, affected modules, contracts (IDs, versions), data needs, security notes, risks, ADRs. **Gate B**. Add a `security-engineer` threat-model update in critical mode.
3. **UX readiness** → `ux-designer` for user-facing work. Output: UX spec with journey, screens, components, hierarchy, responsive behavior, accessibility, loading/empty/error/disconnected states.
   Phases 2 and 3 may run in parallel: they write to different documentation areas.
4. **Implementation planning** (orchestrator):
   - Split into the smallest demonstrable vertical slice(s); each slice covers every needed layer.
   - Identify affected components → developer agents; assign non-overlapping file allow-lists.
   - Confirm shared contracts exist (contract IDs) before any parallel work; otherwise sequence contract-first.
   - Define integration checkpoints, test expectations per AC, and verification commands.
   - Record tasks `ITER-##-T##` with dependencies in the iteration file.
5. **Implementation** → developer agents with [work assignments](../../../docs/templates/work-assignment.md). Parallel only for independent tasks with agreed interfaces. Each returns a completion report; accept `READY_FOR_REVIEW` only with actual build/test output.
6. **Independent review** → `code-reviewer` always; `security-engineer` for security-sensitive changes (auth, tenancy, device communication, personal data, secrets, new dependencies); `ux-designer` (`ux-review`) for user-facing changes. Reviewers receive the diff scope and AC, not the developer's reasoning. The three reviews may run in parallel (all read-only).
   - Any `CHANGES_REQUIRED`: route findings to the owning developer → re-run tests → re-review (cycle +1).
   - **Stop after cycle 3** still failing: set `BLOCKED`, escalate to the human with options and a recommendation.
   - **Gate D** passes only with all required verdicts `APPROVED`.
7. **QA verification** → `qa-engineer`: AC → test → result traceability, failure and edge cases, regression suite, hardware/simulation evidence class. **Gate E**. `FAIL` → owning developer fixes → re-review of the fix → QA again (max 3 cycles for this gate).
8. **Integration validation** → `integration-engineer`: builds, startup, migrations, contracts, real-time paths, E2E workflow, regression. **Gate F**. Same correction rule.
9. **Product acceptance** → `product-owner` with QA/integration reports and demo evidence: `ACCEPTED` / `REJECTED` / `BLOCKED`. **Gate G**. The PO cannot override failed technical or security gates.
10. **Closure** (orchestrator): file reports in `docs/delivery/reports/`, set statuses (`DONE` only if all applicable gates passed), ask the product-owner to update backlog status, record decisions, limitations and risks, write the [delivery report](../../../docs/templates/delivery-report.md), and propose the next highest-value increment.

### Mode scaling

| Phase | Lightweight | Standard | Critical |
|---|---|---|---|
| 1 Product | short story + AC in the assignment | full | full + human confirmation of scope |
| 2 Architecture | conformance note | when needed | mandatory + ADR + threat model update |
| 3 UX | only if visible change | user-facing | user-facing |
| 6 Review | code-reviewer | code + UX/security as applicable | code + security mandatory + architect compliance check |
| 7 QA | developer tests; QA optional | qa-engineer | qa-engineer incl. negative/abuse cases |
| 8 Integration | smoke if cross-component | integration-engineer | integration-engineer + human approval before merge |
| 9 Acceptance | PO confirms in summary | PO verdict | PO verdict + human sign-off |

## Engineering checklist

- [ ] Every story in scope has measurable AC with IDs before implementation starts.
- [ ] Each slice touches all layers needed for an observable end-to-end workflow.
- [ ] No parallel tasks share files; shared contracts existed before parallel start.
- [ ] Every completion report contains actual commands and results.
- [ ] Reviewer ≠ implementer for every change.
- [ ] Correction cycles counted per gate; none exceeds 3.
- [ ] Gate table A–G filled with evidence links or `NOT_APPLICABLE` + reason.
- [ ] Simulated/physical evidence labeled.
- [ ] Delivery state and backlog updated.

## Common mistakes

- Horizontal delivery (all DB, then all API, then UI) → re-slice into end-to-end slices.
- Marking `DONE` after developer tests pass → `DONE` requires gates D–G.
- Orchestrator writes the feature itself to save time → delegate; only minor coordination edits allowed.
- Reviewers given the developer's summary instead of the diff → always give diff scope + AC.
- Infinite fix/review ping-pong → enforce the 3-cycle limit and escalate.
- Quietly narrowing AC when tests fail → only the PO can change AC, visibly, with human confirmation for significant changes.
- Invoking all 15 specialists for a two-file change → select the mode and only the needed agents.

## Output contract

- `docs/delivery/iterations/ITER-##.md` task table and gate table for the feature.
- Reports in `docs/delivery/reports/` (`REV-*`, `SEC-*`, `UXR-*`, `QA-*`, `INT-*`, `DR-*`).
- Updated `docs/delivery/CURRENT_STATE.md`.
- Final summary with feature status from the protocol vocabulary and the list of agents actually invoked.

## Verification

- Every gate entry links to a report or command output that exists in the repository.
- Status `DONE` appears only where gates A–G are `PASSED` or justified `NOT_APPLICABLE`.
- If the delivery touched agent configuration, run `node scripts/validate-agent-ecosystem.mjs`.

## References

- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
- [quality-gates.md](../../../docs/engineering/quality-gates.md), [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [agent-orchestration skill](../agent-orchestration/SKILL.md)
