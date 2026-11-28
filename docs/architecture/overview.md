# SpacePulse — Architecture Overview

| Field | Value |
|---|---|
| Owner | architect |
| Status | ACCEPTED (2026-11-27) — ADR-0003…0009 accepted by human (DEC-010); plain MQTT on isolated demo network (DEC-012) |
| Version | 1 (2026-11-27) |
| Inputs | [product brief](../product/product-brief.md), [business rules](../product/business-rules.md), [MVP scope](../product/mvp-scope.md), FEAT-002/003/004, [technology baseline](../engineering/technology-baseline.md), ADR-0002 |

Architecture style: **one deployable ASP.NET Core modular monolith** + Angular SPA + Mosquitto broker + Python simulator, run with Podman compose. Sized for the 80 h band (DEC-001/005). Rationale: [ADR-0003](decisions/ADR-0003-modular-monolith.md).

## 1. System context (C4 level 1)

```mermaid
flowchart LR
  emp([Employee<br/>Emma, Ben]) -->|HTTPS browser| sp
  fm([FacilityManager<br/>Felix]) -->|HTTPS browser| sp
  op([Demo operator]) -->|runs scenarios| sim
  sp[[SpacePulse<br/>booking + live occupancy + ghost release]]
  sim[Device simulator<br/>SIMULATED source] -->|MQTT derived results| sp
  e84[PSoC Edge E84 kit<br/>radar presence, optional<br/>HW-PHYSICAL source] -->|MQTT over Wi-Fi| sp
  sp -->|MQTT mode command<br/>indicator only| e84
  sp -->|MQTT mode command| sim
```

No external SaaS, SSO, e-mail or building systems. Devices send **derived results only** (BR-017, BR-030); commands drive **indicators only** (BR-025).

## 2. Containers (C4 level 2)

```mermaid
flowchart TB
  subgraph browser[Browser]
    spa[Angular SPA<br/>TypeScript + Tailwind]
  end
  subgraph pod[Podman compose network]
    web[frontend<br/>nginx: static SPA + reverse proxy<br/>/api, /hubs → backend]
    api[backend<br/>ASP.NET Core .NET 10<br/>REST + SignalR hub + MQTTnet client<br/>+ background jobs]
    db[(SQLite file<br/>volume spacepulse-data)]
    mq[broker<br/>Eclipse Mosquitto<br/>auth + ACL]
    sim[simulator<br/>Python + paho-mqtt]
  end
  e84[E84 kit firmware]
  spa -->|HTTPS REST rest:spacepulse-api@v1<br/>WebSocket signalr:room-status@v1| web
  web --> api
  api -->|EF Core| db
  api <-->|MQTT sub telemetry/status/ack, pub command| mq
  sim <-->|MQTT per-device credentials| mq
  e84 <-->|MQTT per-device credentials<br/>host-published port| mq
```

| Compose service | Image / build | Exposed | Health check | Depends on |
|---|---|---|---|---|
| `broker` | `docker.io/library/eclipse-mosquitto:2` (tag UNVERIFIED, pin digest in Iteration 0) | 1883 (LAN, for E84 only) | `mosquitto_sub` on `$SYS` with health user | — |
| `backend` | `deploy/backend.Containerfile` (.NET 10 SDK → aspnet runtime) | internal only | `GET /health/ready` (DB + broker connected) | broker healthy |
| `frontend` | `deploy/frontend.Containerfile` (Node LTS build → nginx unprivileged) | 8080 (proxies `/api/`, `/hubs/`, `/health/live`, `/health/ready` to backend) | `GET /` | backend healthy |
| `simulator` | `deploy/simulator.Containerfile` (Python 3.x slim) | none | process alive + publishes heartbeat | broker healthy |

Startup: `podman compose up -d` then **poll** `podman inspect --format '{{.State.Health.Status}}'` (no `up --wait`, ADR-0002). Same-origin via nginx removes CORS and lets the auth cookie flow to the hub.

## 3. Backend modules (C4 level 3)

| Module | Owns (data prefix) | Responsibilities | Rules |
|---|---|---|---|
| **Identity** | `identity_` users, roles | Seeded demo users, sign-in, current-user, role claims | BR-001, BR-002, DEC-004 |
| **Rooms** | `rooms_` rooms, equipment | Room catalog (seeded), capacity, `OrganizationId` seam | BR-001, BR-008 |
| **Bookings** | `booking_` bookings, slot claims | Search availability, create/cancel, check-in, early release, ghost evaluation + auto-release job | BR-003…BR-015 |
| **Occupancy** | `occupancy_` room state, occupancy events | Per-room state `Occupied/Vacant/Unknown`, staleness sweep, history + known-coverage query, 7-day retention | BR-016…BR-018 |
| **DeviceIntegration** | `device_` device registry, assignments | MQTT adapter (MQTTnet), contract validation, device→room mapping, source class, command publish + ack tracking | BR-017, BR-018, BR-025 |
| **Rewards** | `rewards_` ledger, appeals | EcoPoints append-only ledger, caps, penalties, appeals, reliability score | BR-019…BR-023 |
| **Energy** | `energy_` room mode, switch log | Eco/Comfort decision, pending/ack/Unconfirmed, savings estimate | BR-024…BR-026 |
| *Notifications* | `notify_` | In-app notifications (140 h band; not built in MVP) | BR-031 |
| *Analytics* | read models | Dashboard (140 h band; not built in MVP) | — |

Host-level adapters (no business rules): REST endpoint mapping per module, **Realtime** (SignalR hub + projector that turns integration events into `signalr:room-status@v1` messages), auth middleware, ProblemDetails, health checks.

```mermaid
flowchart LR
  Host --> Identity & Rooms & Bookings & Occupancy & DeviceIntegration & Rewards & Energy
  DeviceIntegration -->|Occupancy.Contracts: ingest| Occupancy
  Bookings -->|Rooms.Contracts| Rooms
  Bookings -->|Occupancy.Contracts: coverage query| Occupancy
  Rewards -->|Bookings.Contracts| Bookings
  Rewards -->|Occupancy.Contracts: evidence| Occupancy
  Rewards -->|DeviceIntegration.Contracts: fault windows| DeviceIntegration
  Energy -->|Occupancy.Contracts| Occupancy
  Energy -->|Bookings.Contracts: upcoming| Bookings
  Energy -->|DeviceIntegration.Contracts: send mode| DeviceIntegration
  Occupancy -. event RoomOccupancyChanged .-> Bookings & Energy & Realtime
  Bookings -. events BookingStatusChanged .-> Rewards & Energy & Realtime
  DeviceIntegration -. events ModeCommandAcknowledged, DeviceFaultMarked .-> Energy & Rewards
  Energy -. event RoomModeChanged .-> Realtime
```

### Dependency rules (enforced by architecture tests, ADR-0003)
| # | Rule |
|---|---|
| D1 | A module may reference another module **only** through its `*.Contracts` namespace, and only along the solid arrows above. Any new arrow needs an architect review. |
| D2 | No cycles. Reverse direction communicates by in-process **integration events** (dotted arrows), dispatched after commit. |
| D3 | No cross-module table access, joins or foreign keys; store foreign IDs as plain values. |
| D4 | Domain code does not reference EF Core, ASP.NET Core, SignalR or MQTTnet. |
| D5 | Only DeviceIntegration references MQTTnet; only Host/Realtime references SignalR. |
| D6 | `BuildingBlocks` holds only technical primitives (IDs, `TimeProvider` use, event dispatcher, ProblemDetails helpers) — no business concepts. |
| D7 | Every handler of an integration event is idempotent; correctness never depends on an event being delivered (pollers recompute from state). |

## 4. Key runtime flows

```mermaid
sequenceDiagram
  participant D as Device/Simulator
  participant B as Mosquitto
  participant DI as DeviceIntegration
  participant O as Occupancy
  participant BK as Bookings
  participant RT as Realtime(SignalR)
  participant UI as SPA
  D->>B: telemetry (derived occupancy, source)
  B->>DI: deliver (backend subscription)
  DI->>DI: validate schema, registry, room, order, source
  DI->>O: RecordOccupancy(roomId, state, observedAt, receivedAt, sourceClass)
  O->>O: persist event + state (1 tx)
  O-->>BK: RoomOccupancyChanged (presence check-in if in window)
  O-->>RT: RoomOccupancyChanged
  RT->>UI: RoomStatusChanged (≤ 2 s p95 from receipt)
```

**Ghost evaluation / auto-release (BR-011…BR-013):** `GhostBookingEvaluator` (Bookings, `BackgroundService` + `PeriodicTimer`, 10 s) selects `Confirmed` bookings with `graceExpiresAtUtc ≤ now`, asks `IOccupancyHistory.GetCoverage(roomId, window)` and decides CheckedIn(presence) / AutoReleased / Unconfirmed with a conditional update (`WHERE Status='Confirmed'`) → idempotent and restart-safe (US-011-AC8). Occupancy staleness sweeper runs every 5 s.

## 5. Quality-attribute scenarios

| ID | Attribute | Scenario | Response measure | Mechanism |
|---|---|---|---|---|
| QA-01 | Latency | Device state change received by backend | Board updated **≤ 2 s p95** (≥ 20 changes, 6 rooms) | In-process pipeline, SignalR push; payload carries `receivedAtUtc` for measurement |
| QA-02 | Timeliness | Grace expiry of a verified ghost booking | `Auto-Released` **≤ 60 s** (target ≤ 20 s) | 10 s evaluator poll |
| QA-03 | Safety of decisions | Room data missing/stale > 30 s | State `Unknown`; never release/penalty/Eco | Staleness sweeper 5 s; coverage ≥ 80 % rule; Unknown→Comfort |
| QA-04 | Integrity | 10 concurrent requests for same room/slot | Exactly 1 confirmed | Slot-claim UNIQUE index + IMMEDIATE tx ([ADR-0004](decisions/ADR-0004-sqlite-efcore-booking-integrity.md)) |
| QA-05 | Recoverability | Backend restarts across grace expiry | Released exactly once ≤ 60 s after start | State in DB, conditional update |
| QA-06 | Resilience | SignalR drops | Banner after 10 s; full resync on reconnect | REST snapshot ([ADR-0005](decisions/ADR-0005-realtime-signalr-rest-resync.md)) |
| QA-07 | Honesty | Any sensor value shown | 100 % carry evidence class | Registry-assigned source class ([ADR-0009](decisions/ADR-0009-simulator-first-class-device-source.md)) |
| QA-08 | Privacy/security | Unknown device or forged room | Rejected at broker (auth/ACL) or adapter (registry) | [ADR-0006](decisions/ADR-0006-mqtt-ingestion-mosquitto-mqttnet.md), [security-boundaries](security-boundaries.md) |
| QA-09 | Performance | Availability search, 50 rooms | ≤ 1 s p95 | Indexed claim lookup |
| QA-10 | Operability | Fresh clone | One command starts stack; CI smoke passes | compose + health polling script |

## 6. Decisions index

| ADR | Title | Status |
|---|---|---|
| ADR-0002 | Podman container runtime | Accepted |
| [ADR-0003](decisions/ADR-0003-modular-monolith.md) | Modular monolith with capability modules | Accepted (DEC-010) |
| [ADR-0004](decisions/ADR-0004-sqlite-efcore-booking-integrity.md) | SQLite + EF Core; slot-claim double-booking guard | Accepted (DEC-010) |
| [ADR-0005](decisions/ADR-0005-realtime-signalr-rest-resync.md) | SignalR push + REST snapshot resync | Accepted (DEC-010) |
| [ADR-0006](decisions/ADR-0006-mqtt-ingestion-mosquitto-mqttnet.md) | MQTT ingestion: Mosquitto + MQTTnet, per-device auth/ACL | Accepted (DEC-010, DEC-012) |
| [ADR-0007](decisions/ADR-0007-demo-authentication.md) | Demo authentication: seeded users + cookie | Accepted (DEC-010) |
| [ADR-0008](decisions/ADR-0008-frontend-toolchain.md) | Angular + Tailwind; pinned Node LTS | Accepted (DEC-010) |
| [ADR-0009](decisions/ADR-0009-simulator-first-class-device-source.md) | Simulator as first-class labelled device source | Accepted (DEC-010) |

Contracts: [contracts/README.md](contracts/README.md). Domain: [domain-model.md](domain-model.md). Security: [security-boundaries.md](security-boundaries.md). Conventions: [guidelines.md](guidelines.md).

## 7. Top technical risks

| ID | Risk | Impact | Mitigation / owner |
|---|---|---|---|
| TR-01 | SQLite write contention (`SQLITE_BUSY`) under concurrent bookings + telemetry writes | Failed requests, flaky concurrency test | WAL, busy timeout, short IMMEDIATE tx, telemetry batched/upserted; test US-005-AC3 on file DB — dotnet-developer |
| TR-02 | podman-compose gaps (`up --wait` hangs), 2 GiB Podman machine memory | Unreliable one-command start / CI | Health polling script; raise machine memory to 4 GiB; CI uses same script — devops |
| TR-03 (=RISK-002) | Node 23 non-LTS vs Angular support matrix | Build breaks / CLI warnings | Pin Node LTS (ADR-0008) via `.nvmrc` + `engines` + CI `setup-node` |
| TR-04 | E84 MQTT/Wi-Fi/TLS capability and clock sync unverified | No HW-PHYSICAL room; wrong timestamps | Backend receipt time is authoritative (ADR-0006); swap rule to SIMULATED — embedded/iot |
| TR-05 | In-process events lost on crash between commit and handler | Missed presence check-in, missing reward | Evaluator recomputes from occupancy history (D7); Rewards idempotent by (bookingId, ruleId) + reconciliation on startup |
| TR-06 | Plain MQTT on demo LAN exposes device credentials | Spoofed telemetry | Per-device creds + ACL; isolated demo network + compensating controls; TLS 8883 optional — risk accepted by human (DEC-012) |
| TR-07 | Testcontainers with Podman unverified | Broker integration tests blocked | Prefer compose-based smoke + in-process fake broker adapter for unit tests |
