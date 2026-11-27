---
name: domain-modeling
description: Builds a pragmatic domain model - ubiquitous language glossary, bounded contexts and context map, aggregates with explicit invariants, entities and value objects, domain events, and lifecycle state machines (Mermaid stateDiagram) - and maps every invariant to tests. Avoids both anemic models and over-engineered DDD. Use when a feature introduces new business concepts or rules, when defining module boundaries for a modular monolith, when an entity has a lifecycle with states and transitions (e.g., booking, device, reward), when business rules (BR-###) must be enforced in code, or when terms are used inconsistently across docs and code. Do not use for HTTP API shape (api-design) or database tuning.
argument-hint: "[bounded context, aggregate or FEAT-###]"
---

# Domain Modeling

## Purpose

Make business rules explicit, named and enforced in one place, so that behavior is consistent across UI, API, background jobs and device ingestion. The model should be just rich enough to protect invariants - no more.

## When to use

- New business concepts, rules (`BR-###`) or lifecycles appear in a feature.
- Defining or validating module boundaries (`architecture-design`).
- Rules are duplicated or contradict each other across code paths (e.g., API and background job both release bookings).
- Terms are inconsistent ("seat", "desk", "space" for the same thing).

Do not use for: endpoint/resource design (`api-design`), event transport and delivery (`event-driven-design`), persistence performance tuning.

## Prerequisites

- Feature specs, stories, AC and `BR-###` (`docs/product/`).
- Architecture overview and module catalog (`docs/architecture/overview.md`).
- Existing code in the affected module - inspect current entities before proposing new ones.
- Unclear rules: ask the product-owner (rule owner); record `ASSUMPTION:` and do not invent business behavior.

## Procedure

1. **Glossary**: list each term with definition, synonyms to avoid, owning context, and code name. One term = one meaning per context. Use the same names in specs, code, API and UI copy.
2. **Bounded contexts**: group terms and rules by cohesive capability; draw a context map (Mermaid `flowchart`) with relationships (upstream/downstream, published language/events, anti-corruption layer for device/external data).
3. **Identify aggregates**: a cluster changed together in one transaction to protect invariants. Rule of thumb: small aggregates; reference other aggregates by ID only.
4. **Write invariants** per aggregate as numbered statements linked to `BR-###`. Example: `INV-BK-1 (BR-003): a room cannot have two Confirmed bookings with overlapping intervals.` Decide where each is enforced: inside the aggregate, by a domain service plus database constraint (cross-aggregate uniqueness), or by a process across time (timers).
5. **Entities vs value objects**: identity and lifecycle -> entity; defined by value, immutable, self-validating -> value object (`TimeSlot`, `RoomId`, `EcoPoints`, `CO2Grams`). Prefer value objects for units, ranges and IDs to eliminate primitive obsession.
6. **State machines** for lifecycles: list states, transitions, triggering command/event, guard (invariant) and side effects. Draw with Mermaid:

   ```mermaid
   stateDiagram-v2
     [*] --> Confirmed: Book
     Confirmed --> CheckedIn: CheckIn [within window]
     Confirmed --> Released: AutoRelease [no presence after grace period]
     Confirmed --> Cancelled: Cancel
     CheckedIn --> Completed: End / timeout
     Released --> [*]
     Cancelled --> [*]
     Completed --> [*]
   ```

   Every transition not drawn is forbidden and must be rejected by code.
7. **Domain events**: past-tense facts raised by aggregates on state change (`BookingReleased`, `OccupancyChanged`). Define payload minimally (IDs, timestamps in UTC, key values). Integration/event transport decisions go to `event-driven-design`.
8. **Behavior placement**: put rules in aggregate methods (`booking.CheckIn(now)`), not in controllers or handlers. Application services orchestrate (load, call, save, publish); they do not decide business outcomes.
9. **Time and external input**: inject a clock abstraction; treat sensor/device data as untrusted input translated at the boundary (anti-corruption) before it affects aggregates.
10. **Map invariants to tests**: one or more unit tests per invariant and per allowed/forbidden transition, named after the rule (`CheckIn_after_window_is_rejected_INV_BK_2`). Cross-aggregate invariants also need an integration test against the real database constraint.

## Engineering checklist

- [ ] Glossary exists; code, API and UI use the glossary names.
- [ ] Each aggregate lists invariants linked to `BR-###`.
- [ ] Aggregates reference other aggregates by ID only.
- [ ] Every lifecycle has a state diagram; undrawn transitions are rejected in code.
- [ ] Value objects validate themselves and are immutable.
- [ ] Business decisions live in the domain, not in controllers/handlers/UI.
- [ ] Clock and device input are abstracted/translated at boundaries.
- [ ] Every invariant and transition has a named test.

## Common mistakes

- **Anemic model** (public setters, logic in services) -> move rules into aggregate methods; make setters private.
- **Over-engineering** (repositories per entity, factories, specifications everywhere, event sourcing) -> add patterns only when an invariant or scenario needs them.
- **Huge aggregates** (Building -> Floors -> Rooms -> Bookings) -> split; enforce cross-aggregate rules with domain services and DB constraints.
- **Device data mutating aggregates directly** -> translate and validate at the boundary; handle duplicates and out-of-order readings.
- **`DateTime.Now` in domain code** -> injected clock, UTC values.
- **Status as free string** -> enum/state type with explicit transitions.

## Output contract

- Domain section in `docs/architecture/overview.md` or `docs/architecture/domain-model.md` (architect only): glossary, context map, aggregates with invariants (`INV-<ctx>-<n>` -> `BR-###`), value objects, domain events, state diagrams.
- Implementation guidance for dotnet-developer/database-engineer: aggregate methods, constraints, tests per invariant.
- New/changed business rule questions returned to the product-owner as `DEC-###` candidates in the completion report.

## Verification

- Every `BR-###` in the feature maps to an invariant or explicitly to UI-only behavior.
- Tests exist for every invariant and transition (search by invariant ID) and pass when run.
- Code review confirms no business rule in controllers, hub handlers or MQTT adapters.
- Glossary terms match type and API names (spot-check five).

## References

- Domain-driven design and microservices guidance: https://learn.microsoft.com/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/
- Mermaid state diagrams: https://mermaid.js.org/syntax/stateDiagram.html
- Repository: [engineering-standards.md](../../../docs/engineering/engineering-standards.md), [feature-specification.md](../../../docs/templates/feature-specification.md)
- Related skills: [architecture-design](../architecture-design/SKILL.md), [event-driven-design](../event-driven-design/SKILL.md), [user-story-writing](../user-story-writing/SKILL.md)
