---
name: mvp-definition
description: Defines the smallest valuable, demonstrable increment - hypothesis and success metric, in-scope and out-of-scope lists, walking skeleton across all components, explicit cut lines for time pressure, and labeling of every capability as physical-hardware, remote-hardware or simulated. Use when planning the first release or a hackathon demo, when scope must be cut because of time or missing hardware, when stakeholders disagree on what "minimum" means, or before iteration planning of a new release. Do not use for general backlog ordering (backlog-management) or for accepting a finished increment (product-acceptance).
argument-hint: "[release or demo name, deadline]"
---

# MVP Definition

## Purpose

Fix the smallest increment that proves the product hypothesis end to end, and make every scope boundary explicit before work starts. A clear MVP prevents half-finished breadth, protects the demo, and makes honest statements about what runs on real hardware versus a simulator.

## When to use

- Planning the first release, a hackathon demo or a pilot.
- Time, capacity or hardware availability forces scope cuts.
- Stakeholders disagree about what must be in the first increment.
- Re-baselining scope after a major risk materializes (`RISK-###`).

Do not use for: ongoing backlog ordering (`backlog-management`), writing AC (`user-story-writing`), increment acceptance (`product-acceptance`).

## Prerequisites

- `docs/product/vision.md` (metrics, non-goals), `roadmap.md`, prioritized `backlog.md`.
- Capacity and deadline from the orchestrator; delivery mode/profile from [delivery-modes.md](../../../docs/engineering/delivery-modes.md).
- Hardware availability statement from embedded-engineer / iot-engineer (which boards, sensors and networks are actually available, and when).
- Missing input: record `ASSUMPTION:` and raise a `DEC-###` candidate; never assume hardware is available.

## Procedure

1. **State the hypothesis**: "We believe <persona> will <behavior> because <capability>; we will know when <metric> reaches <target> in <context>." One primary hypothesis.
2. **Pick the success metric(s)** from the vision that the MVP must move or demonstrate, with the measurement method available in the MVP environment.
3. **List candidate features** from the backlog (MUST/SHOULD), then challenge each: "Does the hypothesis fail without it?" If not, it is out of scope.
4. **Define the walking skeleton**: the thinnest end-to-end path that touches every architectural component once (e.g., simulated sensor -> broker -> backend -> persistence -> real-time push -> UI). Build it first; features thicken it.
5. **Write in-scope and out-of-scope tables.** Out-of-scope items carry a reason (later horizon, non-goal, risk, hardware) so nobody re-adds them silently.
6. **Label evidence class per capability**: `HW-PHYSICAL`, `HW-REMOTE` or `SIMULATED`, plus the fallback if hardware fails (e.g., simulator replays recorded fixtures). Example: "Occupancy detection: HW-PHYSICAL on one room; SIMULATED for the other 11 rooms."
7. **Draw cut lines**: order in-scope items into tiers - Tier 0 (skeleton, never cut), Tier 1 (core value), Tier 2 (differentiators), Tier 3 (polish). Define the trigger date/condition for cutting each tier.
8. **Check capacity**: Tier 0 + Tier 1 must fit within ~60% of capacity; Tier 2 fits the rest; Tier 3 only with slack.
9. **List known limitations** that will be visible in the demo (mock auth, single site, SQLite) so acceptance and pitch are honest.
10. **Review** with architect (skeleton feasibility), orchestrator (capacity), qa-engineer (verifiability) and record decisions as `DEC-###`.

## Engineering checklist

- [ ] One primary hypothesis with measurable success metric.
- [ ] Walking skeleton touches every component and is Tier 0.
- [ ] Every in-scope item links to a `FEAT-###` and has a tier.
- [ ] Every out-of-scope item has a reason.
- [ ] Every hardware-related capability has an evidence class and fallback.
- [ ] Cut-line triggers are dated or condition-based.
- [ ] Tier 0 + Tier 1 fit within ~60% of capacity.
- [ ] Known limitations are listed.

## Common mistakes

- **MVP = all MUSTs from the backlog** -> apply the "hypothesis fails without it?" test per item.
- **Horizontal MVP** (complete backend, no UI) -> the skeleton must be demonstrable end to end.
- **Hardware optimism** -> plan a simulated path for every physical capability; promote to `HW-PHYSICAL` only with evidence.
- **Calling simulated data "live"** -> label it in UI, docs and demo script.
- **Cut lines without triggers** -> cuts happen too late; set the date or condition now.
- **Polish before value** (animations, gamification visuals) -> keep them in Tier 3.

## Output contract

- `docs/product/mvp.md` (product-owner only) containing: hypothesis, success metrics, walking skeleton description, in-scope table (FEAT ID, tier, evidence class, fallback), out-of-scope table (item, reason), cut lines with triggers, capacity check, known limitations, decisions (`DEC-###`).
- Backlog updated with MoSCoW/tier consistent with `mvp.md` (via `backlog-management`).
- Hardware/scope risks reported to the orchestrator for `RISK-###` entries ([risk-register.md](../../../docs/templates/risk-register.md)).
- Completion report ([completion-report.md](../../../docs/templates/completion-report.md)).

## Verification

- Walk the skeleton path on the architecture diagram; every component appears once.
- Every in-scope feature appears in the backlog with matching tier; no out-of-scope item is in the iteration plan.
- Every `SIMULATED` capability is visibly labelled in the planned demo script.
- Orchestrator confirms the capacity check against the [iteration plan](../../../docs/templates/iteration-plan.md).

## References

- Walking skeleton (Alistair Cockburn, via Agile Alliance glossary): https://www.agilealliance.org/glossary/
- Repository: [delivery-modes.md](../../../docs/engineering/delivery-modes.md), [quality-gates.md](../../../docs/engineering/quality-gates.md), [iteration-plan.md](../../../docs/templates/iteration-plan.md), [risk-register.md](../../../docs/templates/risk-register.md)
- Related skills: [backlog-management](../backlog-management/SKILL.md), [product-acceptance](../product-acceptance/SKILL.md), [architecture-design](../architecture-design/SKILL.md)
