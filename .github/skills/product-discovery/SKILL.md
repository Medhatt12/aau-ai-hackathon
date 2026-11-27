---
name: product-discovery
description: Frames the problem space and product direction before any backlog exists - vision, problem statement, stakeholders, personas, jobs-to-be-done, opportunity assessment, success metrics and a now/next/later roadmap. Produces docs/product/vision.md, personas.md and roadmap.md. Use when starting a new product or major initiative, when a brief or challenge statement must be turned into an agreed vision, when personas or success metrics are missing or contested, or when the roadmap must be re-baselined after a significant pivot. Do not use for writing stories (user-story-writing), ordering the backlog (backlog-management) or cutting the first release (mvp-definition).
argument-hint: "[brief, challenge statement or initiative name]"
---

# Product Discovery

## Purpose

Turn a raw brief (hackathon challenge, customer request, internal idea) into an explicit, evidence-based product direction that every downstream agent can trace to. Discovery fixes *why* and *for whom* before anyone decides *what* to build, so that features, MVP cuts and acceptance decisions share one agreed reference point.

## When to use

- A new product, initiative or hackathon challenge starts and `docs/product/vision.md` does not exist.
- Personas, target users or success metrics are missing, vague or disputed between agents.
- A significant pivot or new stakeholder requirement invalidates the current roadmap.
- The orchestrator cannot pass Gate A (product readiness) because direction is unclear.

Do not use for: backlog structure and priority (`backlog-management`), stories and acceptance criteria (`user-story-writing`), release scope cuts (`mvp-definition`), technical design (`architecture-design`).

## Prerequisites

- The source brief (challenge text, customer request, product brief in `docs/product/`). Read it fully; quote constraints verbatim.
- Known constraints: deadline, team, hardware availability, privacy limits, mandated technologies ([technology-baseline.md](../../../docs/engineering/technology-baseline.md)).
- Delivery mode and profile from [delivery-modes.md](../../../docs/engineering/delivery-modes.md) (hackathon discovery takes hours, not weeks).
- If information is missing: inspect existing docs and code first, record the gap as `ASSUMPTION:`, and raise a `DEC-###` candidate to the orchestrator when the assumption would change target users, scope or success metrics.

## Procedure

1. **Extract the brief.** List every explicit requirement, constraint and evaluation criterion in a numbered table with its source quote. Mark each `MUST` (stated), `SHOULD` (implied) or `ASSUMPTION`.
2. **Write problem statements**: *"<Persona> struggles to <job> because <root cause>, which results in <measurable cost>."* Maximum three. Example: "Employees struggle to find a free meeting room because bookings do not reflect real occupancy, which leaves booked rooms empty while others search."
3. **Map stakeholders**: name, interest, influence (H/M/L), and what they must see to say "yes". Include evaluators/jury for competitions and operators (facility management, IT) for enterprise products.
4. **Define 2-4 personas** with goal, context, frustrations, tech comfort, and the moment the product helps. Each attribute is backed by brief evidence or labelled `ASSUMPTION`.
5. **Capture jobs-to-be-done** per persona: "When <situation>, I want to <motivation>, so I can <outcome>." Rank by frequency x pain.
6. **Assess opportunities.** Score each candidate capability for value, reach, confidence and effort (1-5) and name dependency risk (hardware, data, external API). Park items with confidence 1 unless cheap to validate.
7. **Set success metrics**: one north-star plus 2-4 supporting metrics, each with baseline (or `UNKNOWN`), target, measurement method, data source, and whether it is measurable with `SIMULATED` data only. Reject vanity metrics (page views, lines of code).
8. **Draft the vision**: one-sentence vision, value proposition, differentiators, explicit non-goals.
9. **Build the roadmap** as Now / Next / Later horizons linked to opportunities and metrics, not to dates you cannot defend. Mark items that depend on unavailable hardware.
10. **Review with proxies**: architect (feasibility of "Now"), ux-designer (user evidence), orchestrator (timeline). List open questions with proposed `DEC-###` owners in the completion report.

## Engineering checklist

- [ ] Every brief requirement appears in the extraction table with a source quote.
- [ ] Problem statements name a persona, a root cause and a measurable cost.
- [ ] Each persona attribute is evidence-backed or labelled `ASSUMPTION`.
- [ ] Every success metric has target, measurement method and data source.
- [ ] Non-goals are listed explicitly in `vision.md`.
- [ ] Roadmap items reference opportunities; hardware-dependent items are marked.
- [ ] Architect feasibility comment on "Now" items is recorded.
- [ ] Open questions are listed with proposed decision owners.

## Common mistakes

- **Solution-first vision** ("an Angular dashboard with MQTT") -> state the user outcome; technology belongs in architecture.
- **Personas as demographics** -> describe goals, context and frustrations that drive design decisions.
- **Unmeasurable metrics** ("improve sustainability") -> "reduce energy spent on booked-but-empty rooms by 20% vs baseline, measured from occupancy and booking events".
- **Silently dropping brief requirements** -> every requirement is in scope, on the roadmap, or an explicit non-goal with rationale.
- **Assuming hardware capabilities** (sensor accuracy, on-device AI) -> label `ASSUMPTION` and request evidence from embedded-engineer / edge-ai-engineer.
- **Date-driven roadmap with fake precision** -> use horizons; attach dates only to committed iterations.

## Output contract

Written by `product-owner` only (see [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md#9-repository-documentation-map)):

| Path | Required content |
|---|---|
| `docs/product/vision.md` | brief extraction table, problem statements, stakeholders, vision sentence, value proposition, differentiators, non-goals, success metrics table, assumptions, open questions |
| `docs/product/personas.md` | 2-4 personas with goals, context, frustrations, JTBD, evidence/assumption labels |
| `docs/product/roadmap.md` | Now/Next/Later table: item, linked opportunity, metric, dependency, hardware vs simulated note |

Epics derived from the roadmap receive `EPIC-###` IDs in `docs/product/backlog.md` via `backlog-management`. Discovery risks go to the orchestrator for the [risk register](../../../docs/templates/risk-register.md). Finish with a [completion report](../../../docs/templates/completion-report.md), status `READY_FOR_REVIEW` or `BLOCKED`.

## Verification

- Trace test: pick three brief requirements at random; each maps to vision, roadmap or non-goals.
- Metric test: for every metric a reader can name the exact event or query that measures it.
- Feasibility: the architect's comment on "Now" items is recorded in `vision.md` or the completion report.
- Gate A inputs satisfied per [quality-gates.md](../../../docs/engineering/quality-gates.md) and [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md).

## References

- Repository: [quality-gates.md](../../../docs/engineering/quality-gates.md), [delivery-modes.md](../../../docs/engineering/delivery-modes.md), [feature-specification.md](../../../docs/templates/feature-specification.md), [risk-register.md](../../../docs/templates/risk-register.md)
- Protocol: [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
- Related skills: [backlog-management](../backlog-management/SKILL.md), [mvp-definition](../mvp-definition/SKILL.md), [user-story-writing](../user-story-writing/SKILL.md)
