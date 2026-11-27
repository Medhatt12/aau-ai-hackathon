# Contract `mqtt:ack@v1` — Command acknowledgement

| Field | Value |
|---|---|
| ID | `mqtt:ack@v1` |
| Status | **Proposed** — awaiting architect approval (INIT-T06) |
| Owner | iot-engineer (MQTT detail, delegated by architect) |
| Producers | Python simulator (simulated indicator), PSoC Edge E84 firmware |
| Consumers | Backend `DeviceIntegration` adapter (command tracker) |
| Linked | US-021, US-022; BR-025 |
| Related | [`mqtt:command@v1`](mqtt-command-v1.md) (lifecycle §4), [`mqtt:telemetry@v1`](mqtt-telemetry-v1.md) (envelope §2, ingress rules §4) |
| Version | 1.0.0 (2026-11-27) |

## 1. Topic and delivery

| Property | Value |
|---|---|
| Topic | `spacepulse/v1/{orgId}/devices/{deviceId}/ack` |
| Direction | device → backend |
| QoS | **1** (duplicates possible; backend dedups by `messageId` and is idempotent per `commandId` + `result`) |
| Retain | **false** |
| Max payload | 2048 bytes |
| Timing | `completed` within ≤ 3 s of command receipt; backend timeout 5 s per attempt (see command §4) |

## 2. Body

Envelope fields (`schemaVersion`, `messageId`, `deviceId`, `roomId`, `source`, `softwareVersion`, `bootId`, `seq`, `deviceTime`, `timeSynced`) exactly as in `mqtt:telemetry@v1` §2, plus:

| Field | Type | Rule |
|---|---|---|
| `commandId` | UUID | copied from the command; correlation key |
| `attempt` | integer 1–3 | attempt number of the command copy being answered |
| `result` | `accepted` \| `completed` \| `rejected` \| `failed` \| `expired` | see table below |
| `reason` | enum (required unless `accepted`/`completed`) | `invalid_command`, `wrong_device`, `unsupported_capability`, `indicator_fault`, `expired`, `busy` |
| `indicatorMode` | `eco` \| `comfort` \| `unknown` | mode shown **after** handling (required for `completed`/`failed`) |
| `duplicate` | boolean (optional) | `true` when re-publishing a stored ack for an already-handled `commandId` |

| `result` | Meaning | Backend effect |
|---|---|---|
| `accepted` | received and valid, execution in progress (optional) | remain `Pending` |
| `completed` | indicator now shows `params.mode` | `Confirmed` |
| `rejected` | not executed: invalid / wrong device / unsupported | final `Rejected` → UI "Unconfirmed" + reason |
| `failed` | execution attempted, indicator fault | final `Failed` → UI "Unconfirmed" + reason |
| `expired` | received after `expiresAt` | final `Expired` → rule engine may issue a new command |

## 3. Ingress rules (backend)

- Size, schema, identity (topic `{deviceId}` = payload `deviceId`; publisher binding by broker ACL, telemetry §4) and `messageId` dedup as telemetry §4 steps 1–5.
- `seq` ordering is **not** used to drop acks (acks are correlated by `commandId`); the first terminal result per `commandId` wins, later different terminal results are logged as `ack_conflict` and ignored.
- Unknown `commandId` (not issued to this device) ⇒ discard, reason `unknown_command`.
- An ack never changes occupancy state.

## 4. JSON Schema (draft 2020-12)

Extract to `schemas/mqtt-ack-v1.schema.json`.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://spacepulse.local/contracts/mqtt-ack-v1.schema.json",
  "title": "mqtt:ack@v1",
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion","messageId","deviceId","roomId","source","softwareVersion","bootId","seq","deviceTime","timeSynced","commandId","attempt","result"],
  "properties": {
    "schemaVersion": { "type": "string", "pattern": "^1\\.[0-9]+$" },
    "messageId": { "type": "string", "format": "uuid" },
    "deviceId": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{2,47}$" },
    "roomId": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{0,31}$" },
    "source": { "enum": ["simulated", "physical"] },
    "softwareVersion": { "type": "string", "minLength": 1, "maxLength": 32 },
    "bootId": { "type": "string", "format": "uuid" },
    "seq": { "type": "integer", "minimum": 1, "maximum": 9007199254740991 },
    "deviceTime": { "type": "string", "format": "date-time", "pattern": "Z$" },
    "timeSynced": { "type": "boolean" },
    "commandId": { "type": "string", "format": "uuid" },
    "attempt": { "type": "integer", "minimum": 1, "maximum": 3 },
    "result": { "enum": ["accepted", "completed", "rejected", "failed", "expired"] },
    "reason": { "enum": ["invalid_command", "wrong_device", "unsupported_capability", "indicator_fault", "expired", "busy"] },
    "indicatorMode": { "enum": ["eco", "comfort", "unknown"] },
    "duplicate": { "type": "boolean" }
  },
  "allOf": [
    { "if": { "properties": { "source": { "const": "simulated" } } },
      "then": { "properties": { "deviceId": { "pattern": "^sim-" } } },
      "else": { "properties": { "deviceId": { "not": { "pattern": "^sim-" } } } } },
    { "if": { "properties": { "result": { "enum": ["rejected", "failed", "expired"] } } },
      "then": { "required": ["reason"] } },
    { "if": { "properties": { "result": { "enum": ["completed", "failed"] } } },
      "then": { "required": ["indicatorMode"] } }
  ]
}
```

## 5. Examples

Valid — completed (simulated):
```json
{"schemaVersion":"1.0","messageId":"9d8c7b6a-5f4e-4d3c-8b2a-1f0e9d8c7b6a","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":501,"deviceTime":"2026-11-27T13:10:05.640Z","timeSynced":true,"commandId":"5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c","attempt":1,"result":"completed","indicatorMode":"eco"}
```
Valid — duplicate re-ack after retry:
```json
{"schemaVersion":"1.0","messageId":"0a1b2c3d-4e5f-4a6b-9c7d-8e9f0a1b2c3d","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":502,"deviceTime":"2026-11-27T13:10:10.120Z","timeSynced":true,"commandId":"5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c","attempt":2,"result":"completed","indicatorMode":"eco","duplicate":true}
```
Valid — expired (physical, illustrative):
```json
{"schemaVersion":"1.0","messageId":"3c4d5e6f-7a8b-4c9d-8e0f-1a2b3c4d5e6f","deviceId":"pse84-orion-01","roomId":"orion","source":"physical","softwareVersion":"0.1.0+presence@1.0.0","bootId":"c1b2a3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d","seq":233,"deviceTime":"2026-11-27T13:11:00.000Z","timeSynced":true,"commandId":"5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c","attempt":3,"result":"expired","reason":"expired","indicatorMode":"comfort"}
```

Invalid fixtures:

| Case | Mutation | Reason |
|---|---|---|
| A-01 | `result:"failed"` without `reason` | `schema` |
| A-02 | `result:"completed"` without `indicatorMode` | `schema` |
| A-03 | `result:"ok"` | `schema` |
| A-04 | `commandId` never issued to this device | `unknown_command` |
| A-05 | `deviceId` in payload ≠ topic | `identity` |

## 6. Change log
| Date | Version | Change |
|---|---|---|
| 2026-11-27 | 1.0.0 | Initial proposal (INIT-T06). |
| 2026-11-27 | 1.0.1 | F-01: identity check is topic = payload `deviceId`; publisher binding by broker ACL (INIT-T06-c1). |
