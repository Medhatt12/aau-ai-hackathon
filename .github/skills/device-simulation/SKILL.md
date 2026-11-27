---
name: device-simulation
description: Build and run device simulators that are drop-in substitutes for physical IoT devices - same contracts and topics, traffic through the real broker and backend (no parallel fake system), explicit simulation identifiers (e.g. sim- device IDs and a simulated flag), seeded scenario files (YAML/JSON), configurable sensor behavior, failure injection (disconnect, stale data, duplicates, out-of-order, malformed payloads), simulated actuator acknowledgements, deterministic demo scenarios, CLI and tests, with all results labelled SIMULATED. Use when hardware is unavailable or insufficient for development, testing or demos, when adding a scenario or failure mode, when changing a device contract the simulator must follow, or when validating backend behavior under faults.
argument-hint: <scenario name> [contract id]
---

# Device Simulation

## Purpose

A simulator lets backend, UI and integration work proceed without hardware and makes fault and demo scenarios reproducible. It is only valuable if it exercises the *real* path (contracts → broker → backend → UI) and is never mistaken for hardware evidence. This skill defines how to build, run and label such a simulator.

## When to use

- Implementing or extending a simulator (primary agent: `python-developer`; `iot-engineer` for contract alignment).
- Creating deterministic test or demo scenarios (`qa-engineer`, `integration-engineer`).
- Reproducing a defect that needs specific device timing or faults.
- Do not use for: physical bench tests (use `hardware-verification`), MQTT contract design (use `mqtt-integration`), unit-test mocks inside backend code (use `automated-testing`).

## Prerequisites

- Approved device contracts (`docs/architecture/contracts/mqtt-*-v<major>.md`) and their JSON Schemas.
- Running broker and backend per `docs/integration/` startup guide.
- Python and MQTT client versions from the repository (`requirements.txt`/`pyproject.toml`); follow `python-development` conventions.
- If a contract field is ambiguous: do not invent semantics — ask `iot-engineer`/`architect` and record the assumption in the scenario file comment.

## Procedure

1. **Reuse the contracts.** Generate or validate every outgoing payload against the same JSON Schemas the backend uses (load them from the contract location; do not copy). A contract change must fail simulator tests until updated.
2. **Identify simulated sources explicitly.** Device IDs use a reserved prefix (e.g. `sim-`), payloads set `simulated: true` (or the contract's equivalent), and the simulator uses its own broker credentials with the same ACL shape as a device. Backend and UI must be able to show/filter simulated data.
3. **Use the real path.** Publish to the real broker; observe outcomes through backend APIs/UI. No in-process shortcuts into the backend, no fake REST endpoints replicating business logic.
4. **Scenario files.** Each scenario (YAML or JSON) declares: `name`, `description`, `seed`, `timeScale`, devices (ID, room, firmware/model version), per-device signal timelines (state segments with durations and noise), commands expected and ack behavior, injected faults with timing, and expected observable outcomes. See [references/example-scenario.yaml](references/example-scenario.yaml).
5. **Determinism.** All randomness flows from the scenario `seed`; time comes from an injectable clock with `timeScale`; message order is reproducible for a given seed. Log the seed and scenario hash at start.
6. **Configurable sensor behavior.** Model signals with the same semantics as the device: units, ranges, publish intervals, confidence values, `unknown` states, hysteresis effects. Parameters come from the contract/sensor docs, not guesses.
7. **Failure injection** (each enabled per scenario): broker disconnect/reconnect (with LWT), stale data (stop publishing a signal), duplicate `messageId`, out-of-order `sequence`, clock skew, malformed JSON, schema-invalid payload, oversized payload, delayed/missing/negative ack.
8. **Simulated actuators.** Subscribe to `cmd` for simulated devices; reply on `ack` per the contract lifecycle (`accepted`/`completed`/`failed`/`expired`) with configurable latency and failure rate; reflect the new mode in subsequent status messages.
9. **Demo scenarios.** Provide named, deterministic stories with expected outcomes, e.g. SpacePulse "ghost booking": room booked, no presence for N minutes → backend flags ghost booking. Document the timeline and what the audience should see.
10. **CLI.** Provide commands such as `run <scenario> [--seed] [--time-scale] [--broker] [--dry-run]`, `list`, `validate <scenario>`; exit non-zero on validation errors; configuration via env vars/args, never hard-coded credentials.
11. **Tests.** Unit tests for signal generation and fault injection; schema validation tests for every emitted message type; at least one integration test running a short scenario against broker + backend and asserting the expected outcome.
12. **Label evidence.** Every report or demo note produced with the simulator states evidence class `SIMULATED`, scenario name, seed and commit.

## Engineering checklist

- [ ] Payloads validated against the shared contract schemas in tests.
- [ ] Simulated devices identifiable (`sim-` prefix and `simulated: true`).
- [ ] All traffic goes through the real broker and backend.
- [ ] Every scenario has a seed; same seed → same message sequence.
- [ ] Each fault type in the contract test list has an injectable scenario.
- [ ] Simulated actuator acks follow the command/ack lifecycle.
- [ ] Demo scenarios documented with expected outcomes.
- [ ] CLI `validate` rejects invalid scenario files.
- [ ] Results labelled `SIMULATED` with scenario, seed and commit.

## Common mistakes

- Simulator writes directly to the database or calls internal services → publish via broker only.
- Copy of the schemas inside the simulator drifts from the contract → load from the single source.
- `random()` without a seed → flaky tests and non-reproducible demos.
- Simulated data indistinguishable from real → prefix IDs and set the flag.
- Simulator "always healthy" → include stale, duplicate, out-of-order and disconnect scenarios.
- Reporting a simulated run as hardware verification → evidence class stays `SIMULATED`.
- Simulated values outside physical ranges → use documented units and ranges.

## Output contract

- Simulator code, scenario files and tests within the allow-list (e.g. `simulator/` with `scenarios/*.yaml`).
- `README` for the simulator: setup, CLI usage, scenario format, list of fault types, demo scenarios.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with commands, actual results, evidence class `SIMULATED`, scenario names and seeds.

## Verification

- Run the same scenario twice with the same seed; captured broker traffic (e.g. `mosquitto_sub -v`) is identical apart from wall-clock fields.
- Schema test suite passes; a deliberately changed contract field makes it fail.
- Integration test shows the expected backend/UI outcome for at least one demo scenario.

## References

- https://eclipse.dev/paho/
- https://mosquitto.org/documentation/
- https://mqtt.org/mqtt-specification/
- https://json-schema.org/
- [references/example-scenario.yaml](references/example-scenario.yaml)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes
