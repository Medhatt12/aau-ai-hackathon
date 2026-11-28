# ADR-0005: SignalR push with REST snapshot resync

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect, agreed with dotnet-developer + angular-developer |
| Related | US-009, M-06, [signalr-room-status-v1](../contracts/signalr-room-status-v1.md), [rest-api-v1](../contracts/rest-api-v1.md) |

## Context
Board must reflect occupancy/booking changes ≤ 2 s p95 and recover after connection loss (US-009-AC5). Stack is ASP.NET Core + Angular. Visibility rules (BR-009) apply to pushed data.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. SignalR hub + REST snapshot on (re)connect (chosen) | Built into ASP.NET Core; auto-reconnect; WebSocket with fallbacks; cookie auth works same-origin | Client library dependency (`@microsoft/signalr`) |
| B. Server-Sent Events | Simple, HTTP only | Manual reconnect/groups; less .NET tooling |
| C. Polling every 1 s | Trivial | Load, latency jitter, no push |
| D. Browser MQTT over WebSocket | Direct | Exposes broker to browsers; bypasses authZ/visibility |

## Decision
Hub `/hubs/v1/room-status`, `[Authorize]`. Server→client only. Each `RoomStatusChanged` message carries the **full current status of one room** plus a per-room monotonically increasing `sequence`; clients replace state and drop older sequences (idempotent, order-tolerant). On connect/reconnect the client loads `GET /api/v1/rooms/status` and applies only newer pushes. Personal booking changes go to group `user:{userId}`. Payloads contain no booker identity (BR-009). Realtime projector lives in Host, subscribes to integration events, holds no rules.

## Consequences
- Positive: missed messages never corrupt state; simple client reducer.
- Negative: slightly larger messages (full room status) — negligible for ≤ 50 rooms.
- Follow-up: angular-developer implements "Live updates paused" after 10 s disconnected.

## Verification
Integration test with SignalR .NET client: telemetry injected → message received; latency test measures `pushedAt − receivedAtUtc` p95 ≤ 2 s over ≥ 20 changes; contract snapshot test of payload JSON.
