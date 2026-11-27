---
name: user-story-writing
description: Writes INVEST user stories as vertical slices together with measurable acceptance criteria - Given/When/Then scenarios, business rules (BR-###), negative and edge cases, non-functional criteria, and stable AC IDs (US-###-AC<n>). Includes splitting techniques and the rule that approved AC are never silently redefined. Use when turning a feature into stories, when writing or reviewing acceptance criteria, when a story is too large or not testable, when QA reports ambiguous AC, or when a requirement change must be applied to already-approved criteria. Do not use for backlog ordering (backlog-management) or release scoping (mvp-definition).
argument-hint: "[FEAT-### or US-###]"
---

# User Story Writing and Acceptance Criteria

## Purpose

Produce stories small enough to deliver and verify independently, with acceptance criteria precise enough that developers, QA and the product-owner reach the same verdict from the same evidence. Ambiguous criteria are the main cause of review loops and rejected increments.

## When to use

- Decomposing a `FEAT-###` into `US-###` stories, or refining stories toward Definition of Ready.
- Writing, reviewing or repairing acceptance criteria and business rules.
- A story is too large for one iteration, spans several components without user value, or cannot be tested.
- A requirement change affects approved AC.

Do not use for: ordering the backlog (`backlog-management`), deciding release scope (`mvp-definition`), designing endpoints (`api-design`).

## Prerequisites

- Feature spec `docs/product/features/FEAT-###-<slug>.md` and personas from `docs/product/personas.md`.
- Templates: [user-story.md](../../../docs/templates/user-story.md), [acceptance-criteria.md](../../../docs/templates/acceptance-criteria.md).
- Domain glossary (if any) from `domain-modeling`; UX spec if the story has UI.
- Missing input: inspect existing specs/code, record `ASSUMPTION:` in the story, and ask the decision owner when the assumption changes behavior.

## Procedure

1. **Write the story**: "As a <persona>, I want <capability>, so that <outcome>." Use a real persona and an observable outcome.
2. **Check INVEST**: Independent, Negotiable, Valuable, Estimable, Small (fits one iteration with review and QA), Testable. Record any criterion that fails and fix it before continuing.
3. **Slice vertically**: each story touches every layer it needs (UI -> API -> persistence -> device/simulator) for one thin behavior. Splitting techniques, in preferred order:
   - Workflow step (book -> check-in -> release)
   - Business rule variation (one rule per story)
   - Happy path first, then error/edge paths
   - Data variation (one room type, then others)
   - Interface variation (API first, UI next; only when the API alone is demonstrable)
   - Simulated first, physical device later (label evidence class)
   - Spike (time-boxed, output is a decision, not production code)
4. **Extract business rules** as `BR-###` with a single, testable statement, owner and source. Reference the rule from AC rather than restating it. Example: `BR-007: A booking without check-in within 10 minutes of start is auto-released.`
5. **Write AC** with stable IDs `US-###-AC<n>` in Given/When/Then form. Each AC has one behavior, concrete data, and an observable result (UI state, HTTP status, persisted state, emitted event/message).
6. **Add negative and edge cases**: invalid input, unauthorized user, boundary times (exact threshold, time zone, DST), concurrent actions, duplicate/retried requests, device offline or out-of-order data, empty states.
7. **Add non-functional AC** only when measurable: latency ("dashboard reflects occupancy change within 5 s at p95 in the simulated environment"), accessibility (WCAG level), security (role required), privacy (no personal data in telemetry).
8. **State the evidence** each AC needs: automated test level, demo step, and evidence class (`HW-PHYSICAL`, `HW-REMOTE`, `SIMULATED`) for hardware-related AC.
9. **Review** with qa-engineer (testability), architect (feasibility, contracts) and ux-designer (UI behavior). Resolve or log `DEC-###`.
10. **Approve**: mark AC `APPROVED` with date. From then on, changes follow the change rule below.

**Change rule for approved AC:** never edit an approved AC in place to match what was built. Propose the change, get product-owner approval (architect too if contracts change), add a new AC ID or a versioned revision (`US-031-AC2 (rev 2, DEC-014)`), mark the old one `SUPERSEDED by ...`, and notify the orchestrator so affected tests and tasks are updated.

## Engineering checklist

- [ ] Story names a real persona and an observable outcome.
- [ ] INVEST checked; story fits one iteration including review and QA.
- [ ] Each AC has a stable ID, one behavior and concrete values.
- [ ] Every business rule is a `BR-###` referenced by at least one AC.
- [ ] At least one negative case and relevant edge cases (time, concurrency, offline, auth) exist.
- [ ] Non-functional AC have a number, a measurement method and environment.
- [ ] Hardware-related AC state the required evidence class.
- [ ] qa-engineer confirmed every AC is testable.

## Common mistakes

- **Vague words** ("fast", "user-friendly", "correctly") -> replace with thresholds and observable results.
- **Horizontal stories** ("create database tables") -> slice by user behavior.
- **AC that describe implementation** ("uses SignalR") -> describe the observable result; implementation belongs in architecture.
- **Multiple behaviors in one Then** -> split into separate AC.
- **Only happy paths** -> add rejected, unauthorized, duplicate and boundary cases.
- **Redefining AC after implementation** -> follow the change rule; never edit approved AC silently.
- **Simulated evidence presented as physical** -> state the evidence class in the AC.

## Output contract

- Stories in `docs/product/features/FEAT-###-<slug>.md` (or linked story files) using [user-story.md](../../../docs/templates/user-story.md); AC using [acceptance-criteria.md](../../../docs/templates/acceptance-criteria.md). Written by `product-owner` only.
- Required fields per story: `US-###`, parent `FEAT-###`, persona, story text, INVEST notes, `BR-###` list, AC list (ID, Given/When/Then, evidence, status), assumptions, open `DEC-###`.
- AC status: `DRAFT`, `APPROVED`, `SUPERSEDED by <id>`.

## Verification

- qa-engineer can derive at least one test per AC without asking questions ([test-plan.md](../../../docs/templates/test-plan.md)).
- Grep for vague terms (fast, easy, properly, etc.) in AC returns nothing.
- Each `BR-###` is referenced by an AC; each AC references only existing `BR-###`.
- Diff of approved AC shows no in-place edits without a `DEC-###` or revision marker.

## References

- Gherkin reference (Given/When/Then): https://cucumber.io/docs/gherkin/reference/
- Repository: [definition-of-ready.md](../../../docs/engineering/definition-of-ready.md), [user-story.md](../../../docs/templates/user-story.md), [acceptance-criteria.md](../../../docs/templates/acceptance-criteria.md), [feature-specification.md](../../../docs/templates/feature-specification.md)
- Related skills: [backlog-management](../backlog-management/SKILL.md), [domain-modeling](../domain-modeling/SKILL.md), [product-acceptance](../product-acceptance/SKILL.md)
