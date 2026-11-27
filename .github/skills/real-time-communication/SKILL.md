---
name: real-time-communication
description: Procedure for server-to-client real-time updates with ASP.NET Core SignalR - strongly typed hubs, groups per organization/room/resource, hub authorization, versioned message contracts, client reconnect with automatic retry and state resync via REST snapshot, throttling/coalescing of high-frequency telemetry, ordering with sequence numbers or timestamps, scale-out considerations (backplane only when needed), and hub testing. Use when adding or changing a SignalR hub, push message, group membership, live dashboard feed or client connection handling (Angular or other clients); or when live data is stale, duplicated, out of order or leaking across tenants. Not for MQTT device-to-backend messaging (use the MQTT contracts) or REST endpoint implementation (use dotnet-development).
argument-hint: <contract ID or feature, e.g. signalr:occupancy@v1 or FEAT-020>
---

# Real-Time Communication with SignalR

## Purpose

Push state changes to clients so that what users see is correct, current and scoped to what they are allowed to see — including after network drops. The core idea: the push channel carries **deltas**, a REST endpoint provides the authoritative **snapshot**, and every message carries enough ordering information for the client to discard stale updates. Typical agents: `dotnet-developer`, `angular-developer`, `architect` (contract owner), `security-engineer`, `integration-engineer`.

## When to use

- New live feature (e.g. SpacePulse live occupancy, quiet-zone noise level, booking released events).
- Changing hub methods, message shapes, group strategy or connection auth.
- Diagnosing stale/duplicate/out-of-order live data, or cross-tenant leaks.

Do not use for:
- Device → backend telemetry over MQTT → MQTT contracts (`iot-engineer`) + `dotnet-development` for ingestion.
- Plain REST endpoints → `dotnet-development`; UI states → `angular-development`.

## Prerequisites

- Contract `signalr:<name>@v<major>` in `docs/architecture/contracts/` defining hub path, client methods, payloads, groups and auth (authored via the `integration-contracts` skill). If missing, draft a proposal for the `architect`; do not implement an unapproved contract (`BLOCKED`).
- Matching REST snapshot endpoint (`http:<name>@v<major>`).
- SignalR server/client versions from the repository; check official docs for that version.

## Procedure

1. **Design the contract (with the architect).** For each event: name (past tense, e.g. `RoomOccupancyChanged`), payload fields, `entityId`, `version`/`sequence` (monotonic per entity) and `occurredAtUtc`, group it is sent to, expected max rate. Payloads are small DTOs, never EF entities.
2. **Strongly typed hub.** `Hub<IOccupancyClient>` where `IOccupancyClient` declares client methods returning `Task`. Server code outside the hub uses `IHubContext<THub, TClient>`. Keep hub methods thin; they delegate to application services.
3. **Authorization.** `[Authorize]` (policy) on the hub. For browser WebSockets, the access token arrives via `access_token` query string — configure the JWT bearer `OnMessageReceived` event for the hub path only, and ensure tokens in query strings are not logged.
4. **Groups.** On connect (or explicit `Join…` method), derive allowed groups from the user's claims (`org:{orgId}`, `org:{orgId}:room:{roomId}`) and validate any requested room belongs to that org before `Groups.AddToGroupAsync`. Never trust a client-provided group name. Groups are not persisted — clients rejoin after reconnect.
5. **Publish path.** Domain/application event → publisher service → `Clients.Group(...)`. Publish **after** the transaction commits. Include `sequence` so clients can ignore older messages.
6. **Throttle high-frequency data.** Coalesce per entity on the server (latest-wins within a window, e.g. 1 s) using a channel/timer in a `BackgroundService`; send only on meaningful change (threshold/deadband). Define max rate in the contract. For bulk views, send batched updates.
7. **Client connection (Angular).** Build with `withAutomaticReconnect()` and explicit retry delays; expose connection state as a signal (`connected | reconnecting | disconnected`). Register handlers before `start()`. Wrap in one service; components consume signals/observables, not the raw connection.
8. **Resync after (re)connect.** On `start` and `onreconnected`: rejoin groups → fetch REST snapshot → apply buffered deltas with `sequence` > snapshot version → drop older. During `reconnecting`, mark data stale in UI. `onclose` (retries exhausted) → disconnected state with manual retry, and keep retrying with backoff where appropriate.
9. **Ordering and idempotency.** Client keeps `lastSequence` per entity; ignores `sequence <= lastSequence`. Handlers are idempotent.
10. **Scale-out.** Single instance needs nothing extra. Multiple instances require sticky sessions (unless WebSockets-only with `SkipNegotiation`) and a backplane (Redis) or Azure SignalR Service — add only with an ADR when actually scaling.
11. **Tests.** Server: unit-test publisher/coalescer logic with `FakeTimeProvider`; integration-test the hub with `WebApplicationFactory` + `HubConnectionBuilder` using the test server handler (auth, group isolation, message receipt). Client: test the resync/ordering logic with a fake connection.
12. **Verify** and report.

## Engineering checklist

- [ ] Contract ID exists and code matches it (method names, payload fields, version).
- [ ] Hub is strongly typed and authorized; groups derived from claims and validated.
- [ ] Tenant isolation test: user of org A receives nothing for org B.
- [ ] Messages carry `sequence`/version and UTC timestamp; client drops stale ones.
- [ ] Reconnect triggers group rejoin + REST snapshot resync; UI shows reconnecting/disconnected.
- [ ] High-frequency streams coalesced; contract max rate respected (measured).
- [ ] Publishing happens after commit; no EF entities on the wire.
- [ ] No access tokens in logs.

## Common mistakes

- **Relying on SignalR as the source of truth** → missed messages during disconnect; always resync via snapshot.
- **`JoinRoom(roomId)` without ownership check** → cross-tenant data leak; validate against claims.
- **Forwarding every sensor reading** → UI jank, bandwidth waste; coalesce and deadband.
- **Assuming groups survive reconnect** → rejoin in `onreconnected`.
- **Registering client handlers after `start()`** → early messages lost.
- **Showing last value as live while reconnecting** → stale indicator.
- **Adding a Redis backplane "just in case"** → extra infra; only with scale-out ADR.

## Output contract

- Hub, client interface, publisher/coalescer, client connection service and tests in allow-listed paths.
- Contract changes proposed to the `architect` (who writes `docs/architecture/contracts/signalr-<name>-v<major>.md`); breaking changes require a new major version.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) including measured message rate and reconnect test evidence.

## Verification

- `dotnet test` and the frontend test command pass, including tenant isolation and reconnect/resync tests.
- Manual: open two clients (two orgs), trigger changes, confirm isolation; kill the server/network, confirm `reconnecting` UI, then restored state equals REST snapshot.
- Measure messages/second per client under simulated load (e.g. simulator at max rate) against the contract limit.

## References

- SignalR introduction: https://learn.microsoft.com/aspnet/core/signalr/introduction
- Hubs (strongly typed): https://learn.microsoft.com/aspnet/core/signalr/hubs
- Authentication and authorization: https://learn.microsoft.com/aspnet/core/signalr/authn-and-authz
- Groups: https://learn.microsoft.com/aspnet/core/signalr/groups
- JavaScript client: https://learn.microsoft.com/aspnet/core/signalr/javascript-client
- Scale-out: https://learn.microsoft.com/aspnet/core/signalr/scale
- Related skill: [integration-contracts](../integration-contracts/SKILL.md)
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
