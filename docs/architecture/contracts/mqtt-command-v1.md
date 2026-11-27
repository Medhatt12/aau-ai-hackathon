# Contract `mqtt:command@v1` — Indicator mode command (Eco / Comfort)

| Field | Value |
|---|---|
| ID | `mqtt:command@v1` |
| Status | **Proposed** — awaiting architect approval (INIT-T06) |
| Owner | iot-engineer (MQTT detail, delegated by architect) |
| Producers | Backend `DeviceIntegration` adapter (MQTTnet) on behalf of the Eco/Comfort rule (US-020) |
| Consumers | Python simulator (simulated indicator), PSoC Edge E84 firmware (LED/display only, US-022) |
| Linked | US-020, US-021, US-022; BR-024, BR-025 |
| Related | [`mqtt:ack@v1`](mqtt-ack-v1.md) (response), [`mqtt:status@v1`](mqtt-status-v1.md) (`indicatorMode`) |
| Version | 1.0.0 (2026-11-27) |

## 1. Topic and delivery

| Property | Value |
|---|---|
| Topic | `spacepulse/v1/{orgId}/devices/{deviceId}/cmd` |
| Direction | backend → one device (no broadcast/group topics in v1) |
| QoS | **1** + application idempotency by `commandId` |
| Retain | **false — never.** A reconnecting device must not replay stale commands |
| Session | devices connect with **clean session = true** (MQTT 3.1.1) so the broker queues no commands while offline |
| Max payload | **1024 bytes** |
| Device subscription | exactly its own `.../devices/{deviceId}/cmd` (ACL-enforced) |

## 2. Safety scope (BR-025)

The only command type in v1 is `setIndicatorMode`. Its effect is limited to a **simulated indicator** or a **low-voltage LED/display on the development kit**. It must never be wired to mains-powered equipment, HVAC, lighting or building/safety systems. Adding any other actuation is a **new major contract** and requires architect + security review and human approval.

## 3. Body

| Field | Type | Rule |
|---|---|---|
| `schemaVersion` | string | `"1.0"` |
| `commandId` | UUID | correlation ID; **identical across retries** of the same logical command |
| `deviceId` | string | must equal topic `{deviceId}`; device rejects otherwise |
| `type` | `setIndicatorMode` | only value in v1 |
| `params.mode` | `eco` \| `comfort` | target indicator mode |
| `issuedAt` | UTC ISO-8601 (`Z`) | backend time of first attempt |
| `expiresAt` | UTC ISO-8601 (`Z`) | `issuedAt + 20 s` (default); device must not execute after it |
| `attempt` | integer 1–3 | 1 = first send, 2–3 = retries |
| `trigger` | `rule` \| `resync` \| `manual` | why the backend sent it (diagnostics only) |

## 4. Lifecycle, timeouts and retries (backend)

| Step | Rule |
|---|---|
| Send | Command row persisted as `Pending` *before* publish; UI shows mode "pending" (BR-025) |
| Ack timeout | **5 s** per attempt (measured from publish) |
| Retries | **2** retries (attempts 2, 3) with the **same** `commandId`, `issuedAt`, `expiresAt`, `params` |
| Success | ack `completed` ⇒ `Confirmed`; UI "Eco (confirmed)" (US-021-AC1) |
| Intermediate | ack `accepted` ⇒ stays `Pending` (stops nothing; timeout continues to apply to `completed`) |
| Final negative | ack `rejected` \| `failed` \| `expired` ⇒ final state of the same name, **no further retry**, UI "Unconfirmed" with reason |
| Exhausted | no `completed` 5 s after attempt 3 ⇒ `Unconfirmed` (US-021-AC2); total ≈ 15 s |
| Device offline | if device status is `Offline`, do not publish; mark `Unconfirmed (device offline)` immediately |
| Supersede | a new mode command for the same device supersedes any `Pending` one (`Superseded`); acks for superseded commands are logged and ignored |
| Late ack | `completed` after `Unconfirmed`, for the latest command ⇒ `Confirmed (late)`; otherwise ignored |
| Resync | on device `status` `online`/`connect`, or when status `indicatorMode` ≠ desired mode, backend sends a **new** command (`trigger: resync`) |
| Unknown occupancy | rule engine targets `comfort` (fail-safe, BR-024); never `eco` while `Unknown` |

## 5. Device / simulator obligations

1. Validate schema and `deviceId`; invalid ⇒ ack `rejected` (`reason: invalid_command`) if `commandId` is parseable, else drop + local counter.
2. **Dedup:** keep a ring buffer of the last **16** `commandId`s with their final ack. A repeated `commandId` is **not** re-executed; the stored ack is re-published (new `messageId`/`seq`, same `commandId`, `result`).
3. **Expiry:** if `timeSynced` and `now > expiresAt` ⇒ ack `expired`, do not execute. If the clock is not synced the device executes (setting a mode is idempotent) and reports `timeSynced:false` in the ack.
4. Execute (set LED/display or simulated indicator), then ack `completed` within **≤ 3 s** of receipt (US-022-AC1); include the resulting `indicatorMode`. Follow with a `status` `reason: change`.
5. Boot default `indicatorMode = comfort` (fail-safe).

## 6. JSON Schema (draft 2020-12)

Extract to `schemas/mqtt-command-v1.schema.json`.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://spacepulse.local/contracts/mqtt-command-v1.schema.json",
  "title": "mqtt:command@v1",
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion","commandId","deviceId","type","params","issuedAt","expiresAt","attempt","trigger"],
  "properties": {
    "schemaVersion": { "type": "string", "pattern": "^1\\.[0-9]+$" },
    "commandId": { "type": "string", "format": "uuid" },
    "deviceId": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{2,47}$" },
    "type": { "const": "setIndicatorMode" },
    "params": {
      "type": "object", "additionalProperties": false,
      "required": ["mode"],
      "properties": { "mode": { "enum": ["eco", "comfort"] } }
    },
    "issuedAt": { "type": "string", "format": "date-time", "pattern": "Z$" },
    "expiresAt": { "type": "string", "format": "date-time", "pattern": "Z$" },
    "attempt": { "type": "integer", "minimum": 1, "maximum": 3 },
    "trigger": { "enum": ["rule", "resync", "manual"] }
  }
}
```

`expiresAt > issuedAt` cannot be expressed in JSON Schema; producers assert it in tests and devices treat `expiresAt ≤ issuedAt` as `rejected`.

## 7. Examples

Valid — first attempt:
```json
{"schemaVersion":"1.0","commandId":"5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c","deviceId":"sim-orion-01","type":"setIndicatorMode","params":{"mode":"eco"},"issuedAt":"2026-11-27T13:10:05.000Z","expiresAt":"2026-11-27T13:10:25.000Z","attempt":1,"trigger":"rule"}
```
Valid — retry (same `commandId`):
```json
{"schemaVersion":"1.0","commandId":"5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c","deviceId":"sim-orion-01","type":"setIndicatorMode","params":{"mode":"eco"},"issuedAt":"2026-11-27T13:10:05.000Z","expiresAt":"2026-11-27T13:10:25.000Z","attempt":2,"trigger":"rule"}
```

Invalid fixtures:

| Case | Mutation | Expected device behaviour |
|---|---|---|
| C-01 | `params.mode:"off"` | ack `rejected` / `invalid_command` |
| C-02 | `type:"setRelay"` | ack `rejected` / `invalid_command` (no such actuation, BR-025) |
| C-03 | `deviceId` ≠ topic device | ack `rejected` / `wrong_device` |
| C-04 | `expiresAt` in the past (synced clock) | ack `expired`, not executed |
| C-05 | non-JSON body | dropped, local counter |

## 8. Change log
| Date | Version | Change |
|---|---|---|
| 2026-11-27 | 1.0.0 | Initial proposal (INIT-T06). |
