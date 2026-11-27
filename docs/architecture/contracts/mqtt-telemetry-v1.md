# Contract `mqtt:telemetry@v1` — Device telemetry (derived results only)

| Field | Value |
|---|---|
| ID | `mqtt:telemetry@v1` |
| Status | **Proposed** — awaiting architect approval (INIT-T06) |
| Owner | iot-engineer (MQTT detail, delegated by architect) |
| Producers | Python simulator (python-developer), PSoC Edge E84 firmware (embedded-engineer) |
| Consumers | Backend `DeviceIntegration` adapter (MQTTnet, dotnet-developer) |
| Linked | FEAT-003 (US-007, US-008, US-009), FEAT-004 (US-011), FEAT-005 (US-015), FEAT-010 (US-025/026), FEAT-011 (US-027); BR-016, BR-017, BR-018, BR-028, BR-030 |
| Related | [`mqtt:status@v1`](mqtt-status-v1.md), [`mqtt:command@v1`](mqtt-command-v1.md), [`mqtt:ack@v1`](mqtt-ack-v1.md), [strategy](../../hardware/device-communication-and-simulation.md) |
| Version | 1.0.0 (2026-11-27) |

## 1. Topic and delivery

| Property | Value |
|---|---|
| Topic | `spacepulse/v1/{orgId}/devices/{deviceId}/telemetry` (MVP `orgId` = `aau`) |
| Direction | device → backend |
| QoS | **1** (at-least-once; occupancy transitions must not be lost; ingress dedups) |
| Retain | **false** (never retained) |
| Rate | on every occupancy change **and** at least every **10 s** (US-007-AC1); noise ≤ 1 per 10 s (BR-028) |
| Max payload | **2048 bytes** UTF-8 JSON (ingress rejects larger; broker `max_packet_size 4096`) |
| Backend subscription | per-device topics from the registry (prod) / `spacepulse/v1/aau/devices/+/telemetry` (local dev only). Never `#`. |
| Topic segment rules | lowercase `[a-z0-9-]`, IDs only, no names/PII, no leading `/` |

## 2. Envelope (shared by telemetry, status, ack)

| Field | Type | Rule |
|---|---|---|
| `schemaVersion` | string | `"1.0"` (major must be `1`) |
| `messageId` | UUID | unique per message; dedup key |
| `deviceId` | string | must equal topic `{deviceId}` (checked by backend); topic ↔ publisher binding is enforced by the broker ACL (see §4 *Identity binding*) |
| `roomId` | string | device's configured room; backend registry is authoritative — mismatch ⇒ discard (US-008-AC4) |
| `source` | `simulated` \| `physical` | `simulated` ⇔ `deviceId` starts with `sim-`. Backend maps to evidence class `SIMULATED` / `HW-PHYSICAL` (`HW-REMOTE` is set by the registry, never by the device) (BR-018) |
| `softwareVersion` | string | firmware/simulator version **plus presence-algorithm version** as `{sw}+{algo}@{ver}`, e.g. `0.1.0+presence@1.2.0` (E84), `sim-0.1.0+presence@sim` (≤ 32 chars; no schema change) |
| `bootId` | UUID | new value on every boot/process start; announced in `status` |
| `seq` | integer ≥ 1 | strictly increasing per `bootId`, shared counter across telemetry/status/ack |
| `deviceTime` | string | UTC ISO-8601 with `Z`, ms precision |
| `timeSynced` | boolean | `false` if the device clock is not NTP/SNTP synchronized |

## 3. Body (derived results only — BR-017, BR-030)

At least one of `occupancy`, `sound`, `item` is present. **No raw audio, radar frames, images or per-person data may ever be added** (would be a contract violation, not a minor change).

| Field | Type | Meaning |
|---|---|---|
| `occupancy.state` | `occupied` \| `vacant` \| `unknown` | room-level presence; device sends `unknown` during warm-up/sensor fault |
| `occupancy.confidence` | number 0–1 | classifier confidence |
| `sound.levelDbA` | number 20–130 | level aggregated on device over `windowSec` |
| `sound.windowSec` | integer ≥ 10 | aggregation window (BR-028) |
| `sound.calibrated` | boolean | `false` ⇒ UI shows "relative level" |
| `item.potentialItemLeft` | boolean | potential forgotten-item flag (no image) |
| `item.confidence` | number 0–1 | BR-027 threshold 0.7 applied by backend |

## 4. Ingress processing rules (backend)

**Identity binding (security finding F-01):** an MQTT subscriber (MQTTnet) does not receive the publisher's username, so the backend cannot verify it. Binding is therefore enforced by the **broker ACL**: `%u` patterns let a device publish only under its own `{deviceId}` topic segment (username = `deviceId`). An **automated ACL smoke test** proves it (device A cannot publish to or read device B's topics). The backend relies on this and verifies only topic vs payload and the registry (steps 3–4).

Order of checks; any failure ⇒ reject (discard), structured log (no payload body, no secrets), counter `mqtt_rejected_total{reason}`; room state unchanged.

1. Size ≤ 2048 B → else `oversize`.
2. Valid JSON + JSON Schema below → else `malformed` / `schema`.
3. Topic `{deviceId}` == payload `deviceId` → else `identity`.
4. Device registered and active; `roomId` == registry assignment; `source` consistent with `sim-` prefix → else `unknown_device` / `room_mismatch` / `source_mismatch`.
5. **Duplicate:** `messageId` seen in the last 10 min (bounded cache, ≥ 1000 IDs/device) → `duplicate` (dropped silently, counted).
6. **Ordering:** key `(deviceId, bootId)`. `seq ≤ lastAcceptedSeq` for this message type ⇒ `out_of_order`. A `bootId` different from the current one is accepted only if its `deviceTime` (or receive time, see 7) is newer than the last accepted event; it then becomes current and resets `lastAcceptedSeq`. Messages from a superseded `bootId` ⇒ `stale_boot`.
7. **Clock skew:** `eventTime = deviceTime` if `timeSynced` and `|deviceTime − receivedAt| ≤ 5 s`; otherwise `eventTime = receivedAt` and the event is flagged `clockSkew=true`.
8. **Late:** `receivedAt − eventTime > staleThreshold` (30 s) ⇒ stored for history/evidence but **not** applied to current state (`late`).
9. Accepted ⇒ update state with `eventTime`, evidence class, `lastValidOccupancyAt`.

**Staleness (BR-016, BR-028):** occupancy becomes `Unknown` when no *valid occupancy* telemetry was accepted for **> 30 s** (status heartbeats do **not** keep occupancy known). Noise becomes `Unknown` after **60 s**. Device-sent `occupancy.state = unknown` sets `Unknown` immediately. `Unknown` is never mapped to vacant/free/0. Thresholds are environment-configurable (BR-014).

## 5. JSON Schema (draft 2020-12)

To be extracted unchanged to `docs/architecture/contracts/schemas/mqtt-telemetry-v1.schema.json` (follow-up task; this page is the source of truth until then).

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://spacepulse.local/contracts/mqtt-telemetry-v1.schema.json",
  "title": "mqtt:telemetry@v1",
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion","messageId","deviceId","roomId","source","softwareVersion","bootId","seq","deviceTime","timeSynced"],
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
    "occupancy": {
      "type": "object", "additionalProperties": false,
      "required": ["state", "confidence"],
      "properties": {
        "state": { "enum": ["occupied", "vacant", "unknown"] },
        "confidence": { "type": "number", "minimum": 0, "maximum": 1 }
      }
    },
    "sound": {
      "type": "object", "additionalProperties": false,
      "required": ["levelDbA", "windowSec", "calibrated"],
      "properties": {
        "levelDbA": { "type": "number", "minimum": 20, "maximum": 130 },
        "windowSec": { "type": "integer", "minimum": 10, "maximum": 300 },
        "calibrated": { "type": "boolean" }
      }
    },
    "item": {
      "type": "object", "additionalProperties": false,
      "required": ["potentialItemLeft", "confidence"],
      "properties": {
        "potentialItemLeft": { "type": "boolean" },
        "confidence": { "type": "number", "minimum": 0, "maximum": 1 }
      }
    }
  },
  "anyOf": [ { "required": ["occupancy"] }, { "required": ["sound"] }, { "required": ["item"] } ],
  "allOf": [
    { "if": { "properties": { "source": { "const": "simulated" } } },
      "then": { "properties": { "deviceId": { "pattern": "^sim-" } } },
      "else": { "properties": { "deviceId": { "not": { "pattern": "^sim-" } } } } }
  ]
}
```

Consumers must enable `format` assertion for `uuid`/`date-time` (or check equivalently in code). Producers never send fields outside this schema (`additionalProperties: false`); a new optional field is a **minor** version (`1.1`) and requires updating this schema first.

## 6. Examples (shared fixtures — origin `SIMULATED` unless stated)

Valid — simulated occupancy + sound:
```json
{"schemaVersion":"1.0","messageId":"6f1c2a9e-1d2b-4c1e-9a51-0b7e2f0c3a11","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":42,"deviceTime":"2026-11-27T09:50:10.000Z","timeSynced":true,"occupancy":{"state":"vacant","confidence":0.93},"sound":{"levelDbA":34.5,"windowSec":10,"calibrated":false}}
```
Valid — physical E84 presence (illustrative until a `HW-PHYSICAL` capture replaces it):
```json
{"schemaVersion":"1.0","messageId":"a3d0e1f4-7c2b-4b9e-8f10-5e6d7c8b9a01","deviceId":"pse84-orion-01","roomId":"orion","source":"physical","softwareVersion":"0.1.0+presence@1.0.0","bootId":"c1b2a3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d","seq":7,"deviceTime":"2026-11-27T10:04:01.250Z","timeSynced":true,"occupancy":{"state":"occupied","confidence":0.81}}
```
Valid — potential item flag:
```json
{"schemaVersion":"1.0","messageId":"b9e8d7c6-b5a4-4f3e-9d2c-1b0a9f8e7d6c","deviceId":"sim-orion-01","roomId":"orion","source":"simulated","softwareVersion":"sim-0.1.0+presence@sim","bootId":"0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30","seq":310,"deviceTime":"2026-11-27T11:12:00.000Z","timeSynced":true,"item":{"potentialItemLeft":true,"confidence":0.82}}
```

Invalid fixtures (must be rejected with the given reason):

| Case | Mutation of the first valid example | Reason |
|---|---|---|
| I-01 | `"source":"physical"` with `deviceId` `sim-orion-01` | `schema` (source/prefix) |
| I-02 | extra field `"audio":"<base64>"` | `schema` (additionalProperties; BR-030) |
| I-03 | `occupancy.state` = `"free"` | `schema` |
| I-04 | no `occupancy`, `sound`, `item` | `schema` |
| I-05 | `deviceTime` without `Z` (`2026-11-27T10:50:10+01:00`) | `schema` |
| I-06 | body truncated (`{"schemaVersion":"1.0",`) | `malformed` |
| I-07 | same `messageId` re-sent | `duplicate` |
| I-08 | `seq` 41 after 42 accepted (same `bootId`) | `out_of_order` |
| I-09 | `roomId` `lyra` while registry maps device to `orion` | `room_mismatch` |
| I-10 | 3 KB payload (padding in `softwareVersion` irrelevant: size check first) | `oversize` |
| I-11 | `occupancy.peopleBand:"2-4"` (people count dropped, BR-017 v2) | `schema` (additionalProperties) |

## 7. Change log
| Date | Version | Change |
|---|---|---|
| 2026-11-27 | 1.0.0 | Initial proposal (INIT-T06). |
| 2026-11-27 | 1.0.1 | F-01: identity binding via broker ACL + ACL smoke test; backend checks topic = payload `deviceId`, registration, room (INIT-T06-c1). |
| 2026-11-27 | 1.0.2 | Removed `occupancy.peopleBand` (BR-017 v2: Occupied/Vacant only, no people count); `softwareVersion` carries presence-algorithm version (INIT-T06-c2). Still Proposed ⇒ patch. |
