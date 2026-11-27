---
name: architecture-design
description: Produces a pragmatic, evidence-driven architecture - system context and container views (C4-style Mermaid), quality attribute scenarios, evaluated alternatives, module boundaries and dependency rules (modular monolith by default), security boundaries, observability, deployment strategy and technical risks - without speculative patterns. Use when starting a system or major subsystem, before Gate B architecture readiness, when adding a new component or module, when a feature crosses module or trust boundaries, or when quality attributes (latency, availability, privacy) drive design. Do not use for recording a single decision (architecture-decision-records), detailed domain modeling (domain-modeling) or endpoint design (api-design).
argument-hint: "[system, module or feature to design]"
---

# Architecture Design

## Purpose

Give implementers a small set of binding structures - components, boundaries, contracts, dependency rules - derived from real requirements and quality attributes. Good architecture here is the simplest design that meets the stated scenarios and can evolve; every added pattern must pay for itself.

## When to use

- New system, new deployable, or new module; Gate B (architecture readiness) preparation.
- A feature crosses module, process, network or trust boundaries.
- A quality attribute (latency, offline tolerance, privacy, energy) constrains design.
- Re-architecture is proposed (e.g., extract a service) - evaluate with evidence first.

Do not use for: single decisions (`architecture-decision-records`), aggregates and invariants (`domain-modeling`), HTTP resource design (`api-design`), message contracts (`integration-contracts`).

## Prerequisites

- Vision, MVP scope and prioritized features (`docs/product/`).
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md) and [engineering-standards.md](../../../docs/engineering/engineering-standards.md); verify actual versions in project files.
- Existing `docs/architecture/overview.md`, ADRs and contracts; inspect the codebase structure before proposing change.
- Hardware facts from embedded-engineer/iot-engineer. Unknowns become `ASSUMPTION:` entries and `RISK-###` candidates.

## Procedure

1. **Capture drivers**: functional scope (FEAT IDs), constraints (mandated stack, deadline, hardware), and 3-6 quality attribute scenarios in the form *source -> stimulus -> environment -> response -> measure*. Example: "Sensor publishes occupancy change -> backend under normal load -> dashboard updates -> within 2 s p95."
2. **Context view** (C4 level 1, Mermaid `flowchart`): users, the system, external systems/devices, and the protocol on each arrow.
3. **Container view** (C4 level 2): deployables and data stores (SPA, API, broker, database, simulator, device firmware), protocols (HTTPS, WebSocket/SignalR, MQTT), and trust boundaries.
4. **Evaluate alternatives** for each significant choice: at least two options, scored against the quality scenarios, cost and team skill. Record the significant ones as ADRs (`architecture-decision-records`).
5. **Define modules** for the backend (default: modular monolith, one module per bounded context). For each: responsibility, owned data, public API, published events, allowed dependencies. Follow [references/modular-monolith.md](references/modular-monolith.md).
6. **Write dependency rules** as checkable statements ("Module X may reference only `Y.Contracts`"; "Domain projects reference no infrastructure packages") and name how they are enforced (project references, architecture tests).
7. **Define contracts at every boundary** (REST, real-time hub, MQTT topics) and register them via `integration-contracts` before parallel work starts.
8. **Security boundaries**: identify trust zones (browser, API, broker, devices), authentication per boundary, authorization model, secret handling, data classification (personal data in bookings, none in telemetry). Hand threat modeling input to the security-engineer.
9. **Observability**: structured logging with correlation IDs across HTTP -> events -> MQTT, health endpoints, key metrics per quality scenario, and how the demo shows system health.
10. **Deployment strategy**: environments, container topology (e.g., Compose services), configuration and secrets injection, startup order and health checks, data migration approach; coordinate with devops-engineer.
11. **Risks**: list technical risks with likelihood/impact and mitigation (spike, fallback, simulator) and send them to the orchestrator as `RISK-###` candidates.
12. **Prune**: remove any pattern (CQRS, microservices, event sourcing, message bus, generic repositories) not required by a scenario. Note "considered, not needed" in the overview.

## Engineering checklist

- [ ] Every quality scenario has a measurable response.
- [ ] Context and container diagrams render as Mermaid and match the text.
- [ ] Each module lists owned data, public API, events and allowed dependencies.
- [ ] Dependency rules have an enforcement mechanism.
- [ ] Every cross-boundary interaction references a contract ID.
- [ ] Trust boundaries and authN/authZ per boundary are stated.
- [ ] Observability covers each quality scenario.
- [ ] Significant choices have ADRs; risks are handed to the orchestrator.

## Common mistakes

- **Microservices for a small team/demo** -> modular monolith with extractable modules; extract only on evidence.
- **Shared database tables across modules** -> each module owns its tables; others use its public API or events.
- **Diagrams without protocols or trust boundaries** -> label every arrow and zone.
- **Quality attributes as adjectives** ("scalable") -> scenarios with numbers.
- **Designing around assumed device behavior** -> confirm with embedded-engineer; design for offline/out-of-order data.
- **Architecture never enforced** -> add architecture tests or project-reference rules in CI.

## Output contract

- `docs/architecture/overview.md` (architect only): drivers, quality scenarios, context and container diagrams, module catalog, dependency rules + enforcement, security boundaries, observability, deployment view, risks, "considered, not needed".
- ADRs in `docs/architecture/decisions/ADR-####-<slug>.md` ([adr.md](../../../docs/templates/adr.md)).
- Contracts in `docs/architecture/contracts/` (`integration-contracts`).
- Completion report to the orchestrator with Gate B readiness and open `DEC-###`/`RISK-###`.

## Verification

- Mermaid diagrams render without errors in a Markdown preview.
- Each FEAT in the MVP maps to at least one module and container.
- Architecture tests or build references fail when a forbidden dependency is introduced (demonstrate once).
- security-engineer and devops-engineer confirm their sections are actionable; Gate B criteria in [quality-gates.md](../../../docs/engineering/quality-gates.md) are met.

## References

- C4 model: https://c4model.com/
- Mermaid diagrams: https://mermaid.js.org/
- .NET architecture guidance: https://learn.microsoft.com/dotnet/architecture/
- Azure Architecture Center (patterns, quality attributes): https://learn.microsoft.com/azure/architecture/
- Supporting file: [references/modular-monolith.md](references/modular-monolith.md)
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [quality-gates.md](../../../docs/engineering/quality-gates.md), [adr.md](../../../docs/templates/adr.md), [risk-register.md](../../../docs/templates/risk-register.md)
- Related skills: [architecture-decision-records](../architecture-decision-records/SKILL.md), [domain-modeling](../domain-modeling/SKILL.md), [integration-contracts](../integration-contracts/SKILL.md), [event-driven-design](../event-driven-design/SKILL.md)
