# Contract `mqtt:status@v1` — Device status, heartbeat and Last Will

| Field | Value |
|---|---|
| ID | `mqtt:status@v1` |
| Status | **Proposed** — awaiting architect approval (INIT-T06) |
| Owner | iot-engineer (MQTT detail, delegated by architect) |
| Producers | Python simulator, PSoC Edge E84 firmware, broker (LWT on behalf of the device) |
| Consumers | Backend `DeviceIntegration` adapter (device health/last-seen, US-010; evidence badge; indicator mode) |
| Linked | US-007-AC1/AC4, US-010, US-015-AC3, US-020…US-022; BR-016, BR-018, BR-025 |
| Related | [`mqtt:telemetry@v1`](mqtt-telemetry-v1.md) (envelope, ingress rules), [`mqtt:command@v1`](mqtt-command-v1.md) |
| Version | 1.0.0 (2026-11-27) |

## 1. Topic and delivery

| Property | Value |
|---|---|
| Topic | `spacepulse/v1/{orgId}/devices/{deviceId}/status` |
| Direction | device (or broker LWT) → backend |
| QoS | **1** |
| Retain | **true** — the *only* retained message type. Latest status per device is delivered to a (re)subscribing backend. |
| Rate | on connect (`online`), on every change (capability, indicator mode, health), and as **heartbeat every 10 s** |
| Last Will | set at CONNECT: same topic, QoS 1, retain true, `state:"offline"`, `reason:"lwt"` (payload below) |
| Graceful stop | device publishes retained `offline` with `reason:"shutdown"` before DISCONNECT (LWT is then not sent) |
| Max payload | 2048 bytes |
| Decommission | registry removal ⇒ operator publishes an **empty retained payload** to clear the topic |

## 2. Liveness rules (backend)

| Rule | Value |
|---|---|
| MQTT keep-alive (device/simulator) | **15 s** ⇒ broker fires LWT at ≈ 1.5 × keep-alive (≈ 22 s) after silent loss |
| Device `Offline` | retained/LWT `offline` received **or** no message of any type for **> 30 s** (3 × heartbeat) |
| Occupancy `Unknown` | governed by telemetry staleness (> 30 s without valid occupancy telemetry, BR-016) — an `online` heartbeat alone never keeps occupancy known; an `offline` status sets occupancy `Unknown` **immediately** |
| Worst case unplug → `Unknown` | ≤ 30 s + 1 s evaluation tick (meets US-015-AC3 "≤ 35 s") |
| Ordering | envelope `seq`/`bootId` rules of `mqtt:telemetry@v1` §4 apply; **exception:** LWT payloads are composed at connect time (`seq` = 0, stale `deviceTime`) — an `offline`+`lwt` status is applied if its `bootId` equals the current `bootId`, regardless of `seq`/time |
| Retained replay | a retained status received after backend (re)start is treated as *last known* only; it never sets occupancy (occupancy starts `Unknown` until fresh telemetry) |

## 3. Body

| Field | Type | Meaning |
|---|---|---|
| `state` | `online` \| `offline` | connection state |
| `reason` | `connect` \| `heartbeat` \| `change` \| `shutdown` \| `lwt` | why this status was sent |
| `capabilities` | array of `occupancy` \| `sound` \| `item` \| `indicator` | what the device can publish/execute (required when `online`) |
| `indicatorMode` | `eco` \| `comfort` \| `unknown` | mode currently *shown* by the indicator (devices boot in `comfort`, fail-safe) |
| `heartbeatIntervalSec` / `telemetryIntervalSec` | integer 1–60 | declared intervals; backend warns if > 10 |
| `uptimeSec` | integer ≥ 0 | since boot |
| `health` | object (optional) | `sensorOk` bool, `wifiRssiDbm` int −120…0, `bufferedDropped` int ≥ 0 |
| `sim` | object (only when `source = simulated`) | `scenario` string, `seed` integer — evidence labelling (SIMULATED, scenario, seed) |

## 4. JSON Schema (draft 2020-12)

Envelope fields are identical to `mqtt:telemetry@v1` §2, except `seq` minimum is **0** (0 only in LWT payloads). Extract to `schemas/mqtt-status-v1.schema.json`.

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://spacepulse.local/contracts/mqtt-status-v1.schema.json",
  "title": "mqtt:status@v1",
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion","messageId","deviceId","roomId","source","softwareVersion","bootId","seq","deviceTime","timeSynced","state","reason"],
  "properties": {
    "schemaVersion": { "type": "string", "pattern": "^1\\.[0-9]+$" },
    "messageId": { "type": "string", "format": "uuid" },
    "deviceId": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{2,47}$" },
    "roomId": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{0,31}$" },
    "source": { "enum": ["simulated", "physical"] },
    "softwareVersion": { "type": "string", "minLength": 1, "maxLength": 32 },
    "bootId": { "type": "string", "format": "uuid" },
    "seq": { "type": "integer", "minimum": 0, "maximum": 9007199254740991 },
    "deviceTime": { "type": "string", "format": "date-time", "pattern": "Z$" },
    "timeSynced": { "type": "boolean" },
    "state": { "enum": ["online", "offline"] },
    "reason": { "enum": ["connect", "heartbeat", "change", "shutdown", "lwt"] },
    "capabilities": {
      "type": "array", "uniqueItems": true, "maxItems": 4,
      "items": { "enum": ["occupancy", "sound", "item", "indicator"] }
    },
    "indicatorMode": { "enum": ["eco", "comfort", "unknown"] },
    "heartbeatIntervalSec": { "type": "integer", "minimum": 1, "maximum": 60 },
    "telemetryIntervalSec": { "type": "integer", "minimum": 1, "maximum": 60 },
    "uptimeSec": { "type": "integer", "minimum": 0 },
    "health": {
      "type": "object", "additionalProperties": false,
      "properties": {
        "sensorOk": { "type": "boolean" },
        "wifiRssiDbm": { "type": "integer", "minimum": -120, "maximum": 0 },
        "bufferedDropped": { "type": "integer", "minimum": 0 }
      }
    },
    "sim": {
      "type": "object", "additionalProperties": false,
      "required": ["scenario", "seed"],
      "properties": {
        "scenario": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{0,47}$" },
        "seed": { "type": "integer" }
      }
    }
  },
  "allOf": [
    { "if": { "properties": { "source": { "const": "simulated" } } },
      "then": { "properties": { "deviceId": { "pattern": "^sim-" } } },
      "else": { "properties": { "deviceId": { "not": { "pattern": "^sim-" } }, "sim": false } } },
    { "if": { "properties": { "state": { "const": "online" } } },
      "then": { "required": ["capabilities", "indicatorMode", "heartbeatIntervalSec", "telemetryIntervalSec"],
                "properties": { "reason": { "enum": ["connect", "heartbeat", "change"] }, "seq": { "minimum": 1 } } },
      "else": { "properties": { "reason": { "enum": ["shutdown", "lwt"] } } } }
  ]
}
```

## 5. Examples

Valid — online on connect (simulated):
```json
{"schemaVersion":"1.0","messageId":"1e2d3c4b-5a69-4788-9a0b-1c2d3e4f5a6b","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":1,"deviceTime":"2026-11-27T09:40:00.000Z","timeSynced":true,"state":"online","reason":"connect","capabilities":["occupancy","sound","item","indicator"],"indicatorMode":"comfort","heartbeatIntervalSec":10,"telemetryIntervalSec":10,"uptimeSec":0,"sim":{"scenario":"ghost-booking","seed":42}}
```
Valid — LWT registered at connect (published by broker on silent loss):
```json
{"schemaVersion":"1.0","messageId":"7a8b9c0d-1e2f-4a3b-8c4d-5e6f7a8b9c0d","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":0,"deviceTime":"2026-11-27T09:40:00.000Z","timeSynced":true,"state":"offline","reason":"lwt"}
```
Valid — physical heartbeat (illustrative):
```json
{"schemaVersion":"1.0","messageId":"2b3c4d5e-6f70-4812-9a3b-4c5d6e7f8091","deviceId":"pse84-orion-01","roomId":"orion","source":"physical","softwareVersion":"0.1.0+presence@1.0.0","bootId":"c1b2a3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d","seq":120,"deviceTime":"2026-11-27T10:20:00.000Z","timeSynced":true,"state":"online","reason":"heartbeat","capabilities":["occupancy","indicator"],"indicatorMode":"eco","heartbeatIntervalSec":10,"telemetryIntervalSec":10,"uptimeSec":2400,"health":{"sensorOk":true,"wifiRssiDbm":-58,"bufferedDropped":0}}
```

Invalid fixtures:

| Case | Mutation | Reason |
|---|---|---|
| S-01 | `online` without `capabilities` | `schema` |
| S-02 | `state:"offline"`, `reason:"heartbeat"` | `schema` |
| S-03 | physical device with `sim` object | `schema` |
| S-04 | `seq: 0` with `state:"online"` | `schema` |
| S-05 | `indicatorMode:"off"` | `schema` |

## 6. Change log
| Date | Version | Change |
|---|---|---|
| 2026-11-27 | 1.0.0 | Initial proposal (INIT-T06). |
