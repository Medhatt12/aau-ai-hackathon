# ADR-0006: MQTT ingestion — Mosquitto + MQTTnet, per-device auth/ACL

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010; plain MQTT per DEC-012) |
| Date | 2026-11-27 |
| Deciders | architect, iot-engineer, security-engineer |
| Related | BR-016…BR-018, BR-025, US-008, mqtt:telemetry@v1, mqtt:status@v1, mqtt:command@v1, mqtt:ack@v1 (owned by iot-engineer) |

## Context
Simulator and optional E84 kit publish derived occupancy; backend sends indicator commands and needs acks. Devices must not impersonate each other; invalid/unknown/out-of-order messages are discarded. E84 clock sync is unverified.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Mosquitto broker + MQTTnet client in backend (chosen) | Standard, light, ACL with `%u` patterns; E84/paho support MQTT | Extra container |
| B. Embedded MQTTnet server in backend | One process fewer | Couples device availability to backend; weaker ACL tooling |
| C. HTTP ingestion | No broker | Poor fit for devices, commands and LWT |

## Decision
- **Broker:** `allow_anonymous false`; `password_file` + `acl_file` mounted from `deploy/mosquitto/` (generated, git-ignored; only templates committed). One credential **per device** (username = deviceId) and one for the backend. ACL uses `pattern` with `%u` on topics `spacepulse/v1/{orgId}/devices/{deviceId}/{telemetry|status|cmd|ack}`: a device may write only `…/devices/%u/telemetry|status|ack` and read only `…/devices/%u/cmd`; backend reads telemetry/status/ack and writes `cmd`. **Publisher identity is enforced by the broker ACL only** — an MQTTnet subscriber does not receive the publisher's username, so the backend cannot re-check it (security review F-01).
- **Adapter (DeviceIntegration):** one MQTTnet client, QoS per contract, persistent session, auto-reconnect. Pipeline: parse → JSON-schema validate → topic deviceId == payload deviceId (topic is ACL-bound to the username) → deviceId registered + enabled → payload `roomId` == registered room → payload `source` matches registry source class → per-device ordering/dedup as defined in mqtt:telemetry@v1 (`bootId`/`seq`, `messageId`) → `IOccupancyIngestion.Record(...)`. Rejections are logged (no personal data) and counted.
- **Time:** `receivedAtUtc` (backend `TimeProvider`) is authoritative for staleness, check-in window and coverage; device `deviceTime` (+ `timeSynced`) is diagnostic only, so an unsynchronised E84 clock cannot corrupt decisions. Topic/payload/ordering details are owned by the iot-engineer's contracts; where they differ from this ADR, the contract wins and this ADR is amended.
- Device offline (status/LWT) → room `Unknown` immediately.
- Plain MQTT 1883 on an **isolated demo network** with the security-engineer's compensating controls — accepted by the human (DEC-012, 2026-11-27). TLS 8883 remains an option.

## Consequences
- Positive: cross-device spoofing blocked by broker ACL; adapter adds registry/room/source checks; adapter contains no business rules.
- Accepted: a compromised device credential can still send false data for its own room (limited to that room).
- Negative: credential provisioning step for each device; plain MQTT risk on LAN.
- Follow-up: iot-engineer publishes mqtt-*-v1 contracts + schemas; devops scripts credential generation.

## Verification
Adapter unit tests per rejection rule (US-008-AC4/AC5); **automated ACL smoke test in CI** (compose): with device A credentials, publishing to device B's `telemetry` and subscribing to device B's `cmd` are denied (no message reaches the backend subscriber within 3 s), anonymous connect is refused, and A's own topic succeeds.
