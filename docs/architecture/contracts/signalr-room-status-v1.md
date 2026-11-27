# Contract `signalr:room-status@v1`

| Field | Value |
|---|---|
| Owner | architect (implementation: dotnet-developer; consumer: angular-developer) |
| Status | Proposed (INIT-T02) |
| Hub URL | `/hubs/v1/room-status` (same origin) |
| Auth | Cookie session ([ADR-0007](../decisions/ADR-0007-demo-authentication.md)); unauthenticated negotiate → 401; negotiate/connect with non-matching `Origin` → 403 (CSRF/CSWSH, F-03) |
| Protocol | SignalR JSON hub protocol; transports default (WebSockets preferred) |
| Rules | BR-009, BR-016, BR-018, US-009, M-06; design: [ADR-0005](../decisions/ADR-0005-realtime-signalr-rest-resync.md) |

## 1. Groups

| Group | Members | Joined |
|---|---|---|
| `board` | every authenticated connection | automatically on connect |
| `user:{userId}` | connections of that user | automatically on connect |

No client→server hub methods in v1 (clients cannot subscribe to other users' groups).

## 2. Server → client messages

| Method name | Group | Trigger (integration event) | Payload |
|---|---|---|---|
| `RoomStatusChanged` | `board` | `RoomOccupancyChanged`, `Booking*` affecting "now/next", `RoomModeChanged`, stale sweep | `RoomStatus` (identical to REST `GET /api/v1/rooms/status` item) + `pushedAtUtc` |
| `MyBookingChanged` | `user:{userId}` | any `Booking*` event of the user's booking | `{ "booking": Booking, "reason": "Created" \| "Cancelled" \| "CheckedIn" \| "AutoReleased" \| "ReleasedEarly" \| "Unconfirmed" \| "Completed", "pushedAtUtc" }` |
| `SettingsChanged` | `board` | Timer configuration reloaded (rare) | `Timers` (REST S1 shape) |

`RoomStatus`, `Booking`, `Timers` shapes: [rest-api-v1 §2](rest-api-v1.md#2-resources). Every message includes `"contractVersion": 1`.

Example:
```json
{ "contractVersion": 1, "pushedAtUtc": "2026-11-27T10:10:31.120Z",
  "roomId": "orion", "name": "Orion", "capacity": 6, "sequence": 1288,
  "booking": { "now": "Free", "nextStartUtc": "2026-11-27T13:00:00Z", "unconfirmed": false },
  "occupancy": { "state": "Vacant", "unknownReason": null, "evidenceClass": "SIMULATED",
                 "lastUpdatedUtc": "2026-11-27T10:10:30.900Z", "receivedAtUtc": "2026-11-27T10:10:30.900Z" },
  "energy": { "mode": "Comfort", "commandState": "Acknowledged" } }
```

## 3. Client obligations

| # | Rule |
|---|---|
| C1 | On connect **and every reconnect**: call `GET /api/v1/rooms/status`, then apply pushes. |
| C2 | Per room keep the highest `sequence`; ignore messages with `sequence ≤ known` (order-tolerant, idempotent). |
| C3 | Replace the whole room state with the payload (full-state messages, no deltas). |
| C4 | Disconnected ≥ 10 s ⇒ banner "Live updates paused" and mark values stale (US-009-AC5). |
| C5 | Show `Unknown` as text + distinct style; always show the evidence badge when `evidenceClass` ≠ null (BR-016, BR-018). |
| C6 | Ignore unknown properties and unknown method names (forward compatibility). |

## 4. Server guarantees

| # | Guarantee |
|---|---|
| G1 | `sequence` is per room, strictly increasing, persisted (survives restart). |
| G2 | `RoomStatusChanged` is sent ≤ 2 s p95 after the backend received the triggering telemetry (`pushedAtUtc − occupancy.receivedAtUtc`). |
| G3 | No booker name/title in `board` messages (BR-009); `MyBookingChanged` goes only to the booker. |
| G4 | At-most-once delivery; correctness is restored by C1. |

## 5. Versioning
Additive properties/methods keep v1. Removing/renaming a property or changing semantics ⇒ hub `/hubs/v2/room-status` and new file; v1 served until the SPA is migrated.

## 6. Verification
.NET SignalR client integration test per message; JSON snapshot fixtures shared with SPA tests; latency test for G2 (≥ 20 changes, 6 rooms); authorization test: unauthenticated negotiate rejected.
