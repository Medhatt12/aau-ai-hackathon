# Device Communication & Simulation Strategy (v1)

| Field | Value |
|---|---|
| Owner | iot-engineer |
| Status | **Proposed** — awaiting architect approval (INIT-T06) |
| Contracts | [`mqtt:telemetry@v1`](../architecture/contracts/mqtt-telemetry-v1.md), [`mqtt:status@v1`](../architecture/contracts/mqtt-status-v1.md), [`mqtt:command@v1`](../architecture/contracts/mqtt-command-v1.md), [`mqtt:ack@v1`](../architecture/contracts/mqtt-ack-v1.md) |
| Implementers | backend adapter: dotnet-developer (MQTTnet) · simulator: python-developer (paho-mqtt) · firmware: embedded-engineer (PSoC Edge E84) · broker/compose: devops-engineer |
| Version | 1 (2026-11-27) |

## 1. Principle: one contract, interchangeable producers

The simulator and the E84 kit are **drop-in interchangeable**: same broker, topics, schemas, QoS, LWT, heartbeat, command/ack behaviour and ACL shape. They differ only in `deviceId` prefix (`sim-` vs `pse84-`), `source` (`simulated` vs `physical`) and credentials. Swapping a room from simulator to kit = change the registry assignment `roomId → deviceId`; no backend code path differs. The backend derives the evidence badge (`SIMULATED` / `HW-PHYSICAL` / `HW-REMOTE`) from `source` + registry, never the UI from the ID (BR-018).

```
 sim devices (paho)  ─┐                          ┌─► DeviceIntegration adapter (MQTTnet)
 E84 kit (Wi-Fi)     ─┼─► Mosquitto (Podman) ────┤     validate → dedup → order → state
                      │   auth + ACL, retained    │     Occupancy/Unknown, CommandTracker
 backend cmd ◄────────┘   status only             └─► app services → SignalR → UI
```

## 2. Topic tree (MQTT 3.1.1, works with paho, MQTTnet and the E84 SDK client)

```
spacepulse/v1/{orgId}/devices/{deviceId}/telemetry   device → backend   QoS1  retain=no
spacepulse/v1/{orgId}/devices/{deviceId}/status      device → backend   QoS1  retain=YES (+LWT)
spacepulse/v1/{orgId}/devices/{deviceId}/cmd         backend → device   QoS1  retain=no
spacepulse/v1/{orgId}/devices/{deviceId}/ack         device → backend   QoS1  retain=no
```
`orgId` = `aau` for the MVP (single org, BR-001; segment kept for future tenants). `roomId` is **not** in the topic: the registry maps device → room and payload `roomId` is cross-checked (prevents topic rewrites on re-assignment). Topic `v1` = contract major; payload `schemaVersion` = `1.minor`.

## 3. Delivery and size table

| Type | QoS | Retain | Rate | Max bytes | Duplicates | Ordering |
|---|---|---|---|---|---|---|
| telemetry | 1 | no | on change + every 10 s | 2048 | dedup `messageId` (10 min) | `(bootId, seq)`; older ⇒ drop |
| status | 1 | **yes** | connect, change, heartbeat 10 s | 2048 | dedup `messageId` | `(bootId, seq)`; LWT exception |
| cmd | 1 | no | on mode change / resync | 1024 | device ring buffer 16 `commandId`s | n/a (latest supersedes) |
| ack | 1 | no | per command copy | 2048 | dedup `messageId`; first terminal result wins | by `commandId` |

QoS 2 is not used (no end-to-end exactly-once benefit; idempotency is in the application).

## 4. Key timings (production defaults; BR-014 may override per environment, never the device intervals)

| Item | Value | Source |
|---|---|---|
| Telemetry interval / heartbeat interval | 10 s / 10 s | US-007-AC1 |
| MQTT keep-alive | 15 s (LWT ≈ 22 s after silent loss) | this doc |
| Occupancy stale → `Unknown` | > 30 s without valid occupancy telemetry; `offline` status ⇒ immediate | BR-016 |
| Device `Offline` | LWT/`offline` or > 30 s no message | status §2 |
| Noise stale → `Unknown` | > 60 s | BR-028 |
| Clock-skew tolerance | 5 s (else use receive time, flag `clockSkew`) | telemetry §4 |
| Late message (not applied to live state) | event older than 30 s at receipt | telemetry §4 |
| Command ack timeout / retries / expiry | 5 s / 2 retries (same `commandId`) / `expiresAt` = +20 s | BR-025 |
| Device ack latency | ≤ 3 s | US-022-AC1 |
| Dedup window | 10 min, ≥ 1000 IDs per device | telemetry §4 |
| Reconnect backoff (all clients) | 1 s → ×2 → max 30 s, ±20 % jitter | this doc |

## 5. Device identity and provisioning

- `deviceId` = MQTT username = MQTT client ID. Patterns: `sim-{room}-{nn}`, `pse84-{room}-{nn}`.
- **Identity binding (F-01):** the backend (MQTTnet subscriber) cannot see the publisher's username. The **broker ACL** (`%u` patterns, §6) is the only control that ties a publisher to its `{deviceId}` topic segment, and an **automated ACL smoke test** verifies it. The backend checks topic `deviceId` == payload `deviceId`, that the device is registered and active, and that payload `roomId` == the registered room. Otherwise it rejects and counts the message.
- One credential **per device** (simulated devices included — same ACL shape as hardware). Passwords are generated locally into the Mosquitto `password_file` (hashed) and into git-ignored `.env`/device config; **never committed** (examples use placeholders).
- The backend device registry (seed data) holds `deviceId → roomId`, expected `source`, evidence override (`HW-REMOTE`) and `active`. Unknown devices are discarded (BR-017).
- E84: credentials in device config/secure storage on the kit, not in the firmware source repository.

## 6. Broker security (Mosquitto 2.x)

| Setting | Local compose (hackathon) | Production profile |
|---|---|---|
| Anonymous | `allow_anonymous false` (no anonymous anywhere) | `false` |
| Auth | `password_file`, per-device users + `spacepulse-backend` | same, or client certificates |
| Listener | 1883 plain, published on host; reachable on the isolated demo LAN only when the E84 kit is used | **8883 TLS only** (`cafile`/`certfile`/`keyfile` from secrets) |
| ACL | patterns below; backend may use single-level `+` per message type **local only** | backend ACL **generated from the registry** with explicit per-device lines (no wildcards) |
| Limits | `max_packet_size 4096`, persistence on (retained status survives restart) | same |

Device ACL (applies to every device user via `%u`):
```
pattern write spacepulse/v1/aau/devices/%u/telemetry
pattern write spacepulse/v1/aau/devices/%u/status
pattern write spacepulse/v1/aau/devices/%u/ack
pattern read  spacepulse/v1/aau/devices/%u/cmd
```
Backend (local): `user spacepulse-backend` + `topic read spacepulse/v1/aau/devices/+/telemetry|status|ack` (three lines) and `topic write spacepulse/v1/aau/devices/+/cmd`.
**Hackathon limitation (documented, escalated):** plain MQTT on the local/demo LAN means credentials and payloads are readable by anyone on that network. Acceptable only on an isolated demo network with throw-away credentials; production requires TLS. Security-engineer to confirm.

## 7. Client behaviour

**All producers (simulator and firmware):** connect with clean session, keep-alive 15 s, LWT per status contract; publish retained `online` (`reason: connect`, new `bootId`, `seq` restarts at 1); subscribe to own `cmd`; publish telemetry/heartbeat per §4; on broker loss reconnect with backoff, **do not replay buffered telemetry older than 30 s** (keep at most the latest occupancy sample, count drops in `health.bufferedDropped`).

**Backend adapter (MQTTnet):** auto-reconnect with backoff and re-subscribe; hand messages from the receive callback to a bounded channel (drop-oldest + counter on overflow); validate per contract; expose health (`connected`, `lastMessageAt`, rejection counters). On broker outage > 30 s every device's occupancy becomes `Unknown` by the normal staleness rule — no auto-release, penalty or Eco switch follows (BR-016). On restart, occupancy starts `Unknown` until fresh telemetry; retained status only restores last-known device state.

## 8. Simulator (python-developer implements; this section is the contract for it)

| Aspect | Rule |
|---|---|
| Path | Real broker only; bookings set up through the real backend API. No DB writes, no in-process shortcuts. |
| Identity | `sim-` IDs, `source: simulated`, per-device credentials, `sim.scenario` + `sim.seed` in status |
| Schemas | Loaded from `docs/architecture/contracts/schemas/` (after extraction); every emitted message validated in tests |
| Determinism | All randomness from scenario `seed`; injectable clock; same seed ⇒ same event order (US-007-AC3, ±1 s) |
| Time | `timeScale` compresses only the **scripted story**; telemetry/heartbeat stay at real 10 s so stale semantics are unchanged. Demo uses `timeScale: 1` + compressed backend timers (BR-014) |
| Actuator | Simulated indicator subscribes to `cmd`, acks per lifecycle with configurable latency/failure, reflects mode in status |
| CLI | `run <scenario> [--seed] [--broker] [--dry-run]`, `list`, `validate <scenario>` (non-zero exit on error); config via env vars |
| Labelling | Logs, reports and demo notes state `SIMULATED`, scenario, seed, commit |

Scenario file (YAML) — fields: `name`, `description`, `seed`, `timeScale`, `contracts` (IDs), `devices[]` (`deviceId`, `roomId`, `softwareVersion`, `capabilities`, `signals.occupancy|sound|item` timelines, `actuator.ackLatencyMs`, `actuator.result`), `faults[]`, `setup.bookings[]`, `expect[]`.

```yaml
name: ghost-booking
seed: 42
timeScale: 1
devices:
  - { deviceId: sim-orion-01, roomId: orion, softwareVersion: sim-0.1.0+presence@sim,
      capabilities: [occupancy, sound, indicator],
      signals: { occupancy: { timeline: [ { from: 0s, to: 10m, state: vacant, confidence: 0.92 } ] } } }
setup: { bookings: [ { room: orion, start: "T+2m", durationMin: 30 } ] }   # grace 1 min (demo, BR-014)
expect: [ { by: "T+4m", observe: "Orion booking Auto-Released (Verified), board shows Free" } ]
```

Fault types (each injectable per device at a scripted offset): `disconnect` (abrupt ⇒ LWT) / `shutdown` (graceful offline), `device-offline`/`device-online` (stop/resume publishing, US-007-AC4), `stale` (stop one signal), `duplicate` (re-send same `messageId`), `out_of_order` (old `seq`), `clock_skew` (±N s, `timeSynced`), `reboot` (new `bootId`), `malformed` (bad JSON), `schema_invalid`, `oversize`, `identity_mismatch` (payload `deviceId`/`roomId` wrong), `ack_delay`, `ack_missing`, `ack_negative`.

## 9. MVP demo scenarios (all `SIMULATED`, 6 rooms)

| Scenario | Story | Expected outcome |
|---|---|---|
| `baseline-6-rooms` | 6 devices, mixed occupancy, Atlas without device | Board live; Atlas "Unknown — No sensor" (US-008-AC6); all badges `SIMULATED` |
| `ghost-booking` | Orion booked, Vacant whole window | Auto-Released ≤ 60 s after grace (US-011-AC1) |
| `presence-check-in` | Occupied inside window | `CheckedIn` (presence), not released (US-011-AC2) |
| `previous-meeting` | Occupied until before window, then Vacant | Released (US-011-AC5) |
| `sensor-dropout` | Orion `device-offline` across grace expiry | Unknown, **not** released, "Unconfirmed — sensor unknown" (US-011-AC3) |
| `early-release` | Checked-in, then Vacant; user releases via UI | Released-Early, board Free (US-013) |
| `eco-comfort` | Vacant ≥ 10 min, no booking; then booking soon; then dropout | Eco confirmed → Comfort; Unknown ⇒ Comfort (US-020/021) |
| `ack-timeout` | indicator `ack_missing` | 2 retries, then "Unconfirmed" (US-021-AC2) |
| `message-faults` | duplicate, out_of_order, malformed, oversize, reboot | Rejected/ignored and counted; state unchanged (US-008-AC4/AC5) |
| `quiet-zone`, `forgotten-item` (COULD) | 38 dB(A) median; item conf 0.82 / 0.6 | Quiet Zone; notify only at ≥ 0.7 (US-025/027) |

## 10. E84 parity mapping (embedded-engineer; confirm in INIT-T04 spike)

| Contract field | E84 source (on-device, derived only) | Gap/assumption |
|---|---|---|
| `occupancy` | XENSIV radar presence + vacancy timeout (≤ 60 s) | timeout value from spike |
| `sound.levelDbA` | microphone → on-device level per ≥ 10 s; `calibrated:false` | no audio leaves the kit (BR-030) |
| `item` | not in this release (US-029 WONT) | capability omitted |
| `indicator` | on-board LED / 4.3" display only | no mains (BR-025) |
| time | SNTP after Wi-Fi join; `timeSynced:false` until then | |

Compatibility is confirmed when the kit's captured messages validate against the same schemas/fixtures and the `ghost-booking`/`sensor-dropout` AC pass with `HW-PHYSICAL` (US-015). Until then: **gap recorded — not verified on hardware.**

## 11. Required tests (per implementer)

Contract fixtures valid/invalid (all four contracts) · duplicate ignored · out-of-order ignored · stale > 30 s ⇒ Unknown · LWT ⇒ Unknown immediately · reboot (`bootId`) accepted · clock skew flagged · ack timeout + 2 retries ⇒ Unconfirmed · device dedups retried command · expired command not executed · broker restart ⇒ reconnect + re-subscribe · ACL: device cannot publish/read another device's topics.

## 12. Open questions / risks
1. ~~Architect: topic tree, `bootId` + shared `seq`, schema location~~ — accepted as proposed (INIT-T06-c1); schemas/fixtures move to `contracts/schemas/` + `contracts/fixtures/` in ITER-00 (follow-up).
2. Security: plain MQTT on the demo LAN (§6) — accept as hackathon limitation?
3. Product-owner: confirm 10 s interval / 30 s stale. (`peopleBand` removed — BR-017 v2; presence-algorithm version travels in `softwareVersion` as `{sw}+presence@{ver}`.)
4. Embedded: E84 MQTT client support for LWT + retained + QoS 1 and SNTP — verify in INIT-T04.
