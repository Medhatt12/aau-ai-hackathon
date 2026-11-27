---
name: architecture-decision-records
description: Decides when a decision needs an Architecture Decision Record and how to write, number (ADR-####), review, link and evolve it through the Proposed, Accepted, Superseded and Deprecated lifecycle, with options, trade-offs and consequences; routine decisions get a lightweight entry instead. Use when a decision is significant, hard to reverse, cross-cutting or contested (technology choice, module boundary, data store, protocol, security model, deployment topology), when someone asks "why did we choose X", or when an existing decision must be changed. Do not use for overall architecture views (architecture-design) or product decisions (record as DEC-### via the orchestrator).
argument-hint: "[decision topic or ADR-#### to supersede]"
---

# Architecture Decision Records

## Purpose

Preserve the reasoning behind significant technical decisions so that later agents do not re-litigate them, silently violate them, or change them without understanding the consequences. ADRs are short, immutable once accepted, and linked from the code and docs they govern.

## When to use

Write an ADR when at least one applies:

- **Significant**: affects structure, quality attributes, or more than one module/agent (e.g., modular monolith vs services, SignalR for real-time push).
- **Hard to reverse**: data store, persistence model, public contract style, identity provider, firmware/protocol choice.
- **Cross-cutting**: logging, error format, time handling, authentication, versioning policy.
- **Contested**: agents disagree, or a reviewer finding questions an approach.
- **Deviates** from [technology-baseline.md](../../../docs/engineering/technology-baseline.md) or [engineering-standards.md](../../../docs/engineering/engineering-standards.md).

Lightweight alternative for routine, local, easily reversible decisions (library helper choice, folder name): one line in the module README or completion report "Decision: ... because ...". Product decisions go to the orchestrator as `DEC-###`.

Do not use for: describing the whole architecture (`architecture-design`), contract definitions (`integration-contracts`).

## Prerequisites

- Problem context: requirement IDs, quality scenarios, constraints, related ADRs (`docs/architecture/decisions/`).
- Template: [adr.md](../../../docs/templates/adr.md).
- Evidence for options (docs, spike results, measurements). Missing evidence -> run a time-boxed spike or record the uncertainty as a consequence and `RISK-###` candidate.

## Procedure

1. **Check existing ADRs** for the topic. If one exists and still holds, link it instead of writing a new one. If it no longer holds, you are superseding it (step 9).
2. **Allocate the next number**: highest existing `ADR-####` + 1, zero-padded to four digits. File: `docs/architecture/decisions/ADR-####-<kebab-slug>.md`. Never reuse numbers, even for rejected ADRs.
3. **Write context**: forces, constraints, requirement IDs, quality scenarios. Facts only; no solution yet.
4. **List options** (at least two, including "do nothing/keep current" when relevant). For each: description, pros, cons, cost/effort, risk, fit with quality scenarios. Use a small comparison table when more than two criteria matter.
5. **State the decision** in one active sentence: "We will use X for Y."
6. **Write consequences**: positive, negative, and follow-up obligations (architecture tests, contract updates, migration, docs). Negative consequences are mandatory - every decision has some.
7. **Set status** `Proposed`; request review from affected owners (developers, security-engineer for security impact, devops-engineer for deployment impact). Collect objections with evidence.
8. **Accept**: the architect sets `Accepted` with date and deciders. High-impact or irreversible decisions also need human project owner confirmation (see collaboration protocol, decision rights).
9. **Supersede, do not edit**: to change an accepted decision, write a new ADR referencing the old one; set the old ADR's status to `Superseded by ADR-####` (the only allowed edit besides typo fixes). Use `Deprecated` when the decision no longer applies and nothing replaces it.
10. **Link**: reference the ADR from `docs/architecture/overview.md`, affected contracts, module READMEs, and in code where a reader would otherwise "fix" the choice (`// See ADR-0004: UTC storage for all timestamps`). Add enforcement (architecture test, lint rule) where possible.

## Engineering checklist

- [ ] Decision meets at least one ADR trigger (or is recorded lightweight instead).
- [ ] Number is unique and sequential; filename matches `ADR-####-<slug>.md`.
- [ ] At least two options with honest pros and cons.
- [ ] Decision is one clear sentence.
- [ ] Negative consequences and follow-up obligations are listed.
- [ ] Status is one of `Proposed`, `Accepted`, `Superseded by ADR-####`, `Deprecated`.
- [ ] Accepted ADR body is not edited; changes go through superseding.
- [ ] ADR is linked from overview and relevant code/docs.

## Common mistakes

- **ADR written after the fact to justify code** -> write it while options are still open; if retroactive, say so in context.
- **Straw-man alternatives** -> each option must be viable and fairly described.
- **No negative consequences** -> list costs and risks; reviewers reject one-sided ADRs.
- **Editing accepted ADRs** -> supersede with a new ADR.
- **ADR for everything** -> routine decisions use the lightweight entry; ADR fatigue hides important ones.
- **Unlinked ADRs** -> link from code and docs, otherwise developers violate them unknowingly.

## Output contract

- `docs/architecture/decisions/ADR-####-<slug>.md` using [adr.md](../../../docs/templates/adr.md), written by the `architect` only. Required fields: title, status, date, deciders, context, options, decision, consequences (positive/negative/follow-ups), related requirements/ADRs/contracts.
- Status vocabulary: `Proposed` | `Accepted` | `Superseded by ADR-####` | `Deprecated`.
- Index row added in `docs/architecture/overview.md` (ID, title, status).
- Completion report listing new/changed ADR IDs and follow-up tasks for the orchestrator.

## Verification

- List `docs/architecture/decisions/`; numbers are unique and contiguous (gaps only for documented rejected/withdrawn ADRs).
- For every `Superseded` ADR, the superseding ADR exists and links back.
- Search code/docs for the ADR ID; required links exist.
- Follow-up obligations appear as tasks or are marked done with evidence.

## References

- ADR community resources: https://adr.github.io/
- Michael Nygard, "Documenting Architecture Decisions": https://cognitect.com/blog/2011/11/15/documenting-architecture-decisions
- Repository: [adr.md](../../../docs/templates/adr.md), [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
- Related skills: [architecture-design](../architecture-design/SKILL.md), [integration-contracts](../integration-contracts/SKILL.md)
