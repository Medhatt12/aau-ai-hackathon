---
name: event-driven-design
description: Designs event-based interactions safely - distinguishing in-process domain events from integration events, at-least-once delivery, idempotent consumers and deduplication keys, ordering and out-of-order handling, event naming and versioning, eventual-consistency trade-offs, the outbox pattern only when justified, and explicit criteria for when NOT to use events. Use when modules or services must react to state changes, when ingesting device/sensor messages, when adding background reactions (notifications, points, analytics), when duplicates or ordering bugs appear, or before introducing a message broker or outbox. Do not use for HTTP endpoint design (api-design) or wire-level contract registration (integration-contracts).
argument-hint: "[event, producer/consumer pair or FEAT-###]"
---

# Event-Driven Design

## Purpose

Use events where they decouple real reactions to facts, and make every consumer correct under duplicates, delays and reordering. Events are a consistency trade-off, not a default; this skill decides when they pay off and how to make them reliable.

## When to use

- A state change in one module triggers reactions in others (booking released -> notify, award/deduct points, update analytics).
- Device/sensor messages drive backend state (occupancy, noise, energy telemetry).
- Duplicate processing, lost updates or ordering bugs are observed.
- Someone proposes a broker, outbox, saga or event sourcing.

Do not use for: request/response API design (`api-design`), registering message schemas and versions (`integration-contracts`), modeling aggregates (`domain-modeling`).

## Prerequisites

- Domain events and state machines from `domain-modeling`; module catalog from `architecture-design`.
- Delivery guarantees of the actual transport (in-process dispatcher, MQTT QoS level, SignalR) - check official docs for the version in use; never assume exactly-once.
- AC that define acceptable staleness (e.g., "dashboard reflects change within 5 s").

## Procedure

1. **Decide if an event is warranted.** Use an event when the producer should not know its consumers, multiple consumers react, or the reaction can be delayed. **Do not** use events when: the caller needs the result now (use a call), only one consumer exists in the same module (call a method), the reaction must be atomic with the change (same transaction), or debugging/latency cost outweighs decoupling.
2. **Classify**:
   - *Domain event* - inside a module/aggregate, in-process, may run in the same unit of work.
   - *Integration event* - crosses module/process boundary, public contract, published after commit, versioned.
   - *Telemetry/device message* - external, untrusted, high-volume; translated at the boundary into commands/domain events.
3. **Name and shape**: past tense, business language (`BookingReleased`, not `BookingUpdated`). Envelope fields: `eventId` (UUID), `type`, `version` (major), `occurredAt` (UTC ISO 8601), `source`, `correlationId`, aggregate/subject ID, `sequence` (if ordering matters), minimal payload. Prefer IDs + changed facts over full entity snapshots.
4. **Assume at-least-once delivery.** Every consumer is idempotent: dedupe by `eventId` (processed-message table with retention) or make the effect naturally idempotent (upsert, set-state rather than increment). For device messages without IDs, define a dedup key (e.g., `deviceId + sequence` or `deviceId + timestamp + type`).
5. **Handle ordering**: guarantee is per key at best (per device, per aggregate). Consumers compare `sequence`/`occurredAt` with stored state and ignore stale events ("last-writer-wins by sequence"), or buffer briefly when gaps matter. Document clock-skew tolerance for device timestamps.
6. **Define failure handling**: retry with backoff for transient errors, poison message path (log + dead-letter table/topic) after N attempts, alert/metric on dead letters. Never silently drop.
7. **Decide publish reliability**: in-process dispatch after commit is acceptable when losing an event on crash is tolerable or recoverable (e.g., recomputable analytics). Use a **transactional outbox** only when a lost integration event breaks a business rule (e.g., points never awarded) and the crash window is realistic; record the decision as an ADR.
8. **Document eventual consistency**: for each consumer, the maximum acceptable lag, what the user sees meanwhile, and how inconsistency is corrected (reconciliation job, replay).
9. **Version events**: additive fields only within a major version; consumers ignore unknown fields; breaking change -> new `version`, publish both during migration (see `integration-contracts`).
10. **Observe**: log `eventId`/`correlationId` on publish and consume; metrics for lag, retries, dead letters.
11. **Test**: duplicate delivery, out-of-order delivery, consumer failure + retry, poison message, and (if outbox) crash between commit and publish.

## Engineering checklist

- [ ] Each event passes the "is an event warranted" test, with rationale.
- [ ] Domain vs integration vs telemetry classification recorded.
- [ ] Past-tense name; envelope contains `eventId`, `occurredAt` (UTC), `version`, `correlationId`.
- [ ] Every consumer is idempotent with a defined dedup key.
- [ ] Ordering scope and stale-event rule documented per consumer.
- [ ] Retry, dead-letter and alerting defined.
- [ ] Outbox used only with an ADR justification.
- [ ] Tests for duplicate, out-of-order and failure cases exist and pass.

## Common mistakes

- **Assuming exactly-once** -> design idempotent consumers; MQTT QoS 1 and retries produce duplicates.
- **`XxxUpdated` with full entity** -> specific facts with minimal payload.
- **Events as remote procedure calls** ("SendEmailRequested" expecting a reply) -> use a command/call.
- **Publishing before commit** -> consumers see data that is later rolled back; publish after commit or via outbox.
- **Incrementing counters on each event** -> duplicates double-count; use dedup or set-based updates.
- **Outbox/broker "for the future"** -> add when the failure mode is demonstrated and recorded.
- **Trusting device timestamps blindly** -> validate, bound skew, use server receipt time as fallback.

## Output contract

- Event catalog section in `docs/architecture/overview.md` (architect): event name, class, producer, consumers, envelope/payload, dedup key, ordering scope, staleness bound, failure handling.
- Integration event and MQTT payload contracts registered via `integration-contracts` (`docs/architecture/contracts/`).
- ADR for broker/outbox/saga introduction ([adr.md](../../../docs/templates/adr.md)).

## Verification

- Tests demonstrate: same event delivered twice -> single effect; older event after newer -> no regression; failing consumer -> retried then dead-lettered.
- Logs show `correlationId` from HTTP/MQTT ingress through all consumers for one demo flow.
- Measured lag under demo load is within the documented staleness bound.

## References

- Domain events (Microsoft .NET architecture guide): https://learn.microsoft.com/dotnet/architecture/microservices/microservice-ddd-cqrs-patterns/domain-events-design-implementation
- Event-driven architecture style: https://learn.microsoft.com/azure/architecture/guide/architecture-styles/event-driven
- CloudEvents specification: https://cloudevents.io/
- MQTT specifications (QoS semantics): https://mqtt.org/mqtt-specification/
- Related skills: [domain-modeling](../domain-modeling/SKILL.md), [integration-contracts](../integration-contracts/SKILL.md), [architecture-decision-records](../architecture-decision-records/SKILL.md)
