---
name: integration-contracts
description: Defines, versions and governs contracts between components - REST (OpenAPI), real-time hub messages (e.g., SignalR), and MQTT topics with JSON Schema payloads - in a contract registry at docs/architecture/contracts/<kind>-<name>-v<major>.md with IDs <kind>:<name>@v<major>. Covers semantic versioning, backward compatibility, the change protocol (propose, architect approves, owners notified, consumer tests), contract tests and schema validation, and shared fixtures used by both simulator and real devices. Use when two components or agents must agree on an interface before parallel work, when adding or changing a topic, hub method or endpoint, when simulator and firmware must emit identical payloads, or when integration fails on a mismatch. Do not use for internal module APIs (architecture-design) or endpoint semantics (api-design).
argument-hint: "[contract ID, e.g. mqtt:telemetry@v1]"
---

# Integration Contracts

## Purpose

Make every cross-component interface an explicit, versioned, testable artifact so that firmware, simulator, backend and frontend can be built in parallel and integrate on the first attempt. The contract, not either implementation, is the source of truth.

## When to use

- Before parallel work across a boundary (backend <-> frontend, device/simulator <-> backend, backend <-> external service).
- Adding or changing an endpoint, hub method/message, MQTT topic or payload.
- Simulator and physical device must be interchangeable.
- Integration failure caused by field names, units, types, topics or timing.

Do not use for: in-process module contracts (`architecture-design`), HTTP semantics and error design (`api-design`), event reliability (`event-driven-design`).

## Prerequisites

- Architecture overview (containers, protocols) and related ADRs.
- Producer and consumer owners (e.g., embedded-engineer + python-developer produce telemetry; dotnet-developer consumes; angular-developer consumes hub messages).
- Existing registry in `docs/architecture/contracts/`; reuse and extend before creating new contracts.
- Verify protocol/library versions in project files (MQTT version, SignalR client/server) and consult their official docs.

## Procedure

1. **Identify the contract**: kind (`rest`, `hub`, `mqtt`, `event`), name, major version -> ID `<kind>:<name>@v<major>` (e.g., `mqtt:telemetry@v1`, `hub:occupancy@v1`, `rest:bookings@v1`). File: `docs/architecture/contracts/<kind>-<name>-v<major>.md`.
2. **Write the contract page** with: ID, status (`Proposed`/`Accepted`/`Deprecated`), owner, producers, consumers, purpose, linked FEAT/AC/ADR, change log, and the kind-specific section:
   - **REST**: OpenAPI document location and operations (see `api-design`).
   - **Hub**: hub path, server->client methods and client->server methods with payload schemas, groups/subscription rules, auth, reconnect behavior, delivery expectation (best-effort; clients resync via REST on reconnect).
   - **MQTT**: topic pattern with defined segments (e.g., `<org>/<site>/<roomId>/<sensorType>/v1`), allowed wildcards for subscribers, direction, QoS, retain flag, expected rate, max payload size, Last Will message, auth/ACL per client type.
3. **Define payloads with JSON Schema** stored next to the page (e.g., `docs/architecture/contracts/schemas/mqtt-telemetry-v1.schema.json`): required fields, types, units in field names or descriptions (`temperatureC`, `co2Ppm`), ranges, enums, `additionalProperties` policy, timestamps UTC ISO 8601, `schemaVersion`, message ID/sequence for dedup (see `event-driven-design`).
4. **Provide examples and shared fixtures**: valid and invalid example messages in `docs/architecture/contracts/fixtures/<contract>/`. The simulator, firmware tests and backend contract tests consume the **same** fixtures. Label each fixture's origin (`SIMULATED`, `HW-PHYSICAL` capture).
5. **Apply semantic versioning**:
   - Patch: documentation/clarification only.
   - Minor: additive and optional (new optional field, new message type consumers may ignore).
   - Major: anything breaking - removing/renaming fields, changing type/unit/meaning, making optional required, changing topic structure, QoS or retain semantics. New major = new ID and file; old one stays until consumers migrate.
6. **Compatibility rules**: producers never send fields outside the schema version they declare; consumers ignore unknown fields (tolerant reader) and validate required ones; during a major migration the producer publishes both versions or the consumer accepts both.
7. **Change protocol**: (a) proposer opens a change in the contract page with status `Proposed` and impact list; (b) architect approves or rejects (iot-engineer details MQTT sections when delegated); (c) orchestrator notifies all affected owners and creates tasks; (d) consumer/contract tests are updated **before** or with the producer change; (e) status `Accepted`, change log updated. No implementation may change a contract unilaterally.
8. **Contract tests**: producers validate emitted messages against the schema in tests; consumers run tests that feed every valid fixture (accepted) and invalid fixture (rejected with a logged reason). REST: compare generated OpenAPI with the registered one.
9. **Runtime validation at boundaries**: backend validates inbound MQTT payloads against the schema (or equivalent typed validation) and rejects/dead-letters invalid messages with metrics.
10. **Register** the contract in the registry index `docs/architecture/contracts/README.md` (ID, status, owner, producers, consumers).

## Engineering checklist

- [ ] ID follows `<kind>:<name>@v<major>`; filename matches.
- [ ] Producers, consumers and owner are named.
- [ ] Payloads have JSON Schema with units, ranges and required fields.
- [ ] MQTT: topic segments, QoS, retain, rate, LWT and ACL defined.
- [ ] Hub: methods, groups, auth and reconnect/resync behavior defined.
- [ ] Valid and invalid fixtures exist and are shared by simulator, device tests and backend tests.
- [ ] Version bump matches the semantic versioning rules.
- [ ] Change went through propose -> approve -> notify -> consumer tests.

## Common mistakes

- **Contract lives only in code** -> registry page + schema are the source of truth.
- **Simulator emits a "friendlier" payload than firmware** -> both validated against the same schema and fixtures.
- **Silent breaking change as minor** (unit change Celsius -> Kelvin) -> major version.
- **Unbounded wildcards and no ACL** (`#` for all clients) -> per-client topic permissions.
- **Retained messages for events** -> retain only current-state topics; events must not replay as new.
- **Relying on real-time push for correctness** -> clients resync state via REST after reconnect.

## Output contract

- `docs/architecture/contracts/<kind>-<name>-v<major>.md` (architect; MQTT detail by iot-engineer when delegated) with required fields above.
- `docs/architecture/contracts/schemas/*.schema.json`, `docs/architecture/contracts/fixtures/<contract>/*.json`.
- Registry index row; change log entry; completion report listing contract IDs, affected owners and required consumer test updates.

## Verification

- Every schema validates as JSON Schema; every valid fixture passes and every invalid fixture fails validation (run the repository's schema test command).
- Producer and consumer contract tests pass in CI.
- Integration run shows the simulator and (when available) the device publishing schema-valid messages; evidence class recorded in the [integration report](../../../docs/templates/integration-report.md).

## References

- JSON Schema: https://json-schema.org/
- OpenAPI Specification: https://swagger.io/specification/
- MQTT specifications: https://mqtt.org/mqtt-specification/
- ASP.NET Core SignalR: https://learn.microsoft.com/aspnet/core/signalr/introduction
- Semantic Versioning: https://semver.org/
- Related skills: [api-design](../api-design/SKILL.md), [event-driven-design](../event-driven-design/SKILL.md), [architecture-design](../architecture-design/SKILL.md)
