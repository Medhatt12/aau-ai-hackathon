---
name: mqtt-integration
description: Design and implement reliable, secure MQTT integration between devices, simulators, broker and backend - hierarchical versioned topics, QoS per message type, retained status only, Last Will and Testament, heartbeats, command/ack correlation with timeouts and retries, idempotency and dedup, ordering via sequence numbers and device timestamps, clock skew, JSON Schema validation at ingress, size limits, Mosquitto authentication/ACL/TLS, managed reconnect in the backend client (e.g. MQTTnet) and simulator client (e.g. paho-mqtt), and broker-outage behavior. Use when defining or changing MQTT topics or payloads, adding a device command, configuring the broker, writing MQTT client code, or debugging lost, duplicated, stale or out-of-order messages.
argument-hint: <message type or contract id e.g. mqtt:telemetry@v1>
---

# MQTT Integration

## Purpose

MQTT makes it easy to publish and very easy to get delivery, ordering, retention and authorization wrong. This skill fixes the topic and payload design, delivery semantics and broker security up front, so devices, simulator and backend interoperate through one contract and degrade predictably when the network or broker fails.

## When to use

- Defining/changing MQTT contracts (primary agent: `iot-engineer`; `architect` approves contracts).
- Implementing MQTT clients: backend (`dotnet-developer`), simulator (`python-developer`), firmware (`embedded-engineer`).
- Broker configuration and deployment (`devops-engineer`); review (`security-engineer`, `code-reviewer`).
- Do not use for: browser real-time push (use `real-time-communication`), sensor value semantics (use `sensor-integration`), simulator scenarios (use `device-simulation`), general API design (use `api-design`).

## Prerequisites

- Contract files in `docs/architecture/contracts/` (e.g. `mqtt-telemetry-v1.md`); if missing, draft them with the `architect` before coding.
- Broker and client library versions from the repository (compose files, `.csproj`, `requirements.txt`); consult the official docs for those versions.
- Device identity/provisioning approach (per-device credentials or certificates).

## Procedure

1. **Topic design.** Use a fixed hierarchy, e.g. `{org}/{site}/{room}/{deviceId}/{telemetry|status|cmd|ack}` (SpacePulse example: `acme/hq/r-204/pse84-01/telemetry`). Rules: lowercase, no spaces, no PII, no leading `/`, IDs not names. Contract version goes in the payload (`schemaVersion`) or a `v1` segment — choose once in the contract. Backend subscribes with narrow wildcards (`+/+/+/+/telemetry`), never `#` in production.
2. **Payload envelope (JSON).** Required fields: `schemaVersion`, `messageId` (UUID), `deviceId`, `sequence` (monotonic per device, resets announced on boot), `deviceTime` (UTC ISO-8601), `timeSynced` (bool), `simulated` (bool), plus type-specific body. Define a JSON Schema per message type and a max size (e.g. a few KB); reject larger messages.
3. **QoS per message type.** Telemetry: QoS 0 or 1 (loss tolerable vs. not, decided per contract). Status/heartbeat: QoS 1. Commands and acks: QoS 1 with application-level idempotency. Avoid QoS 2 unless a contract justifies it; it does not give end-to-end exactly-once across your application.
4. **Retained messages.** Retain only the latest `status` (online/offline, firmware/model version, health). Never retain commands (a reconnecting device would re-execute stale commands) or telemetry. Clear retained messages with an empty retained payload when decommissioning.
5. **Last Will and Testament + heartbeat.** Each client connects with LWT on its `status` topic (`{"state":"offline"}`, retained, QoS 1) and publishes retained `online` after connect. Heartbeat/status every N seconds; backend marks the device `unknown/offline` after a documented timeout (e.g. 3× interval) even without LWT.
6. **Commands and acknowledgements.** Command carries `commandId`, `issuedAt`, `expiresAt`, `type`, parameters. Device replies on `ack` with `commandId`, `result` (`accepted|rejected|completed|failed|expired`), `reason`. Backend: timeout → bounded retries with the same `commandId` → final `failed` surfaced to users. Device: dedup by `commandId` (keep a small fixed ring buffer), ignore expired commands.
7. **Idempotency, dedup and ordering.** Ingress dedups by `messageId` (bounded cache/time window). Order per device by `sequence`; discard or flag older-than-last messages for state updates; use `deviceTime` for event time but tolerate skew — if `|deviceTime - receiveTime|` exceeds a threshold, use receive time and flag `clockSkew`.
8. **Ingress validation.** Backend validates topic segments against the payload (`deviceId` in topic == payload), JSON Schema, size and ranges before any business logic; invalid messages are logged (without secrets) and counted, never crash the consumer.
9. **Broker configuration (Mosquitto).** Dev may allow local unauthenticated access only on `localhost`. All other environments: `allow_anonymous false`, password file or certificates, per-device ACL (device may publish only its own `telemetry/status/ack`, subscribe only its own `cmd`), backend account scoped to required patterns, TLS listener for any non-local traffic, persistence configured as required. Credentials come from secrets, never committed.
10. **Backend client (e.g. MQTTnet).** Use the library's documented reconnect pattern for your version (managed/auto-reconnect or explicit reconnect loop with backoff and jitter); re-subscribe on reconnect; process messages off the receive callback via a bounded channel/queue; expose health (connected, last message time) to health checks.
11. **Simulator / scripts (e.g. paho-mqtt).** Same envelope, topics and schemas; set LWT; use `reconnect_delay_set`-style backoff as documented for the installed version; `simulated: true`.
12. **Broker outage behavior.** Define per side: device buffers last N telemetry samples (fixed-size) or drops with counter; backend marks all devices `unknown` after timeout, keeps booking logic safe (never auto-release rooms because of missing data); UI shows connectivity state.
13. **Test** with the real broker: schema-invalid message, duplicate `messageId`, out-of-order `sequence`, expired command, broker restart, device LWT.

## Engineering checklist

- [ ] Topic hierarchy and wildcard subscriptions documented in the contract; no PII in topics.
- [ ] Envelope with `schemaVersion`, `messageId`, `deviceId`, `sequence`, `deviceTime`, `simulated`.
- [ ] JSON Schema per message type; size limit enforced at ingress.
- [ ] QoS and retain flag documented per message type; commands never retained.
- [ ] LWT + retained online status + heartbeat timeout implemented.
- [ ] Commands have `commandId`, expiry, ack, timeout and bounded retry; device dedups.
- [ ] Ingress dedup by `messageId`; ordering by `sequence`; skew handling defined.
- [ ] Non-dev broker: no anonymous, per-device ACL, TLS for non-local listeners.
- [ ] Backend reconnect with backoff and re-subscribe verified by broker restart test.
- [ ] Missing data never leads to "free"/"off" decisions.

## Common mistakes

- Retaining commands → stale execution on reconnect; retain only status.
- Assuming QoS 1 means no duplicates → it is at-least-once; dedup by ID.
- Subscribing to `#` in backend → wildcard to the needed message types only.
- Trusting `deviceId` in the payload → compare with topic and the authenticated client's ACL.
- One shared broker user for all devices → per-device credentials and ACL.
- Heavy processing inside the receive callback → enqueue and process asynchronously.
- Treating no telemetry as "vacant" → `unknown` after the timeout.

## Output contract

- Contract detail in `docs/architecture/contracts/mqtt-<name>-v<major>.md` (iot-engineer section, approved by `architect`): topics, envelope, schemas, QoS/retain table, command/ack lifecycle, timeouts.
- JSON Schema files where the repository keeps contracts (path agreed in the contract), used by backend and simulator tests.
- Broker configuration files (no secrets) and client code within the allow-list.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with integration test commands and results.

## Verification

- Integration tests against a real broker container pass for: invalid schema rejected, duplicate ignored, out-of-order ignored/flagged, expired command rejected, reconnect after broker restart.
- `mosquitto_sub`/`mosquitto_pub` with a device account cannot read another device's `cmd` or publish to another device's topics (ACL proof).
- Device power-off produces `offline` status via LWT within keep-alive tolerance.

## References

- https://mqtt.org/mqtt-specification/
- https://mosquitto.org/documentation/
- https://github.com/dotnet/MQTTnet
- https://eclipse.dev/paho/
- https://json-schema.org/
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — contract IDs
