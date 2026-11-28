# ADR-0009: Simulator as a first-class, labelled device source

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect, iot-engineer (human confirms DEC-002) |
| Related | BR-018, BR-030, US-007, FEAT-005, ADR-0006 |

## Context
Hardware (E84 radar) is unverified; the hypothesis must be demonstrable without it (DEC-002). Simulated data must never be presented as physical. The same AC should run against simulated and physical sources.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Python simulator speaking the **same MQTT contracts** as devices, own credentials, registry-assigned source class (chosen) | Exercises the real ingestion path; swap rule is config-only | Separate container |
| B. In-backend fake data generator | Fast | Skips broker/validation; not representative; labelling risk |
| C. Replay files loaded into DB | Deterministic | No live path, no commands/acks |

## Decision
- `src/simulator` (Python, paho-mqtt): one MQTT identity per simulated device; scenario files (YAML/JSON) with timed steps incl. `device-offline/online`; deterministic ordering; also acknowledges mode commands for the simulated indicator.
- **Evidence class** (BR-018: `SIMULATED`, `HW-PHYSICAL`, `HW-REMOTE`) is a property of the **device registry entry**, not trusted from the payload alone. Payload `source` (per iot-engineer contract) must match the registry class, else the message is discarded. The class is stored with every occupancy event and returned in every REST/SignalR payload carrying sensor-derived values.
- Swapping a room from simulator to E84 = reassigning the room in the registry (seed/config), not code.
- Demo controls (run scenario) stay in the simulator CLI for the MVP; no backend endpoint.

## Consequences
- Positive: one ingestion path; honest labels end-to-end.
- Negative: none significant; mapping agreed with mqtt:telemetry@v1 — payload `simulated`→`SIMULATED`, `physical`→`HW-PHYSICAL`; `HW-REMOTE` set by registry only.
- Note (2026-11-27): no E84 kits are available; hardware may only be reachable via Infineon Live Lab. Such devices are registered with class `HW-REMOTE` — supported by this decision without redesign; the payload/registry consistency rule for remote devices is aligned in the mqtt contracts (iot-engineer).

## Verification
Contract test: every simulator message validates against mqtt:telemetry@v1; UI/REST test: 100 % of rooms fed by simulator report `SIMULATED` (US-009-AC6); mismatch test: physical-registered device sending `simulated` is rejected.
