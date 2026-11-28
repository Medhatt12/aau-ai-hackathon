# SpacePulse — Architecture Guidelines

| Field | Value |
|---|---|
| Owner | architect |
| Status | ACCEPTED for ITER-00 (ITER-00-A1, 2026-11-27; §9 added) |
| Version | 2 (2026-11-27) |
| Related | [overview.md](overview.md), ADR-0003…ADR-0009 |

## 1. Repository layout

```text
src/
  backend/
    SpacePulse.sln
    SpacePulse.Host/                     # Program.cs, DI, auth, ProblemDetails, health, Realtime hub + projector
    SpacePulse.BuildingBlocks/           # IDs, event dispatcher, clock helpers, problem helpers (no business)
    Modules/
      SpacePulse.Modules.Identity/
      SpacePulse.Modules.Rooms/
      SpacePulse.Modules.Bookings/
      SpacePulse.Modules.Occupancy/
      SpacePulse.Modules.DeviceIntegration/
      SpacePulse.Modules.Rewards/
      SpacePulse.Modules.Energy/
    tests/
      SpacePulse.Architecture.Tests/
      SpacePulse.Modules.<Name>.Tests/   # unit + module integration
      SpacePulse.Api.Tests/              # WebApplicationFactory end-to-end over HTTP/SignalR
  frontend/                              # Angular workspace; .nvmrc; src/app/{core,features,shared,contracts}
  simulator/                             # Python package, scenarios/, tests/ (pytest)
firmware/                                # E84 projects (embedded-engineer)
deploy/
  compose.yaml                           # broker, backend, frontend, simulator
  *.Containerfile
  mosquitto/                             # mosquitto.conf, acl.template, passwd generator (no secrets)
  scripts/wait-healthy.(ps1|sh)          # polls health (no `up --wait`, ADR-0002)
.env.example
docs/
```

## 2. Module structure (inside one project)

```text
SpacePulse.Modules.Bookings/
  Contracts/          # PUBLIC: IBookingQueries, IBookingGhostCommands, DTOs, integration events
  Domain/             # internal: Booking aggregate, value objects, policies (pure, no EF/ASP.NET)
  Application/        # internal: use cases (CreateBooking, CheckIn, Release, EvaluateGhosts)
  Infrastructure/     # internal: BookingsDbContext, configurations, migrations
  Endpoints/          # internal: MapBookingsEndpoints(this IEndpointRouteBuilder)
  Jobs/               # internal: GhostBookingEvaluator (BackgroundService)
  BookingsModule.cs   # public: AddBookingsModule(IServiceCollection, IConfiguration)
```

| Rule | Detail |
|---|---|
| Visibility | Only `Contracts/*` and `<Name>Module` are `public`; `InternalsVisibleTo` own test project only |
| Use cases | Plain classes/handlers called by endpoints; no mediator library unless an ADR justifies it |
| Persistence | EF Core directly in use cases/infrastructure; no generic repository layer |
| Data | One `DbContext` per module, table prefix (`booking_`), own migrations; startup applies migrations in module order Identity → Rooms → DeviceIntegration → Occupancy → Bookings → Rewards → Energy |
| Events | `IIntegrationEventPublisher` from BuildingBlocks; publish after `SaveChanges`; handlers idempotent |
| Jobs | Owned by the module of the rule; `PeriodicTimer` + `TimeProvider`; one scope per tick; conditional updates |
| Config | Options classes bound from `SpacePulse:<Module>:*`; validated at startup (`ValidateOnStart`) |

## 3. Time

| Rule | Detail |
|---|---|
| Clock | Inject `TimeProvider` everywhere; never `DateTime.Now/UtcNow` in modules (architecture test) |
| Storage | UTC only; persisted as sortable values ([ADR-0004](decisions/ADR-0004-sqlite-efcore-booking-integrity.md)) |
| Display | SPA converts UTC → org timezone (default Europe/Vienna, field `timeZone` of `GET /api/v1/settings/timers`) |
| Timers | `SpacePulse:Timers:*`; non-default values surfaced via `GET /api/v1/settings/timers` (BR-014) |
| Tests | `FakeTimeProvider` (Microsoft.Extensions.TimeProvider.Testing — version UNVERIFIED) to advance time in job tests |
| Device time | Diagnostic only; backend receipt time drives decisions (ADR-0006) |

## 4. Error handling and logging

| Rule | Detail |
|---|---|
| Expected failures | Use cases return a result with a problem `code` from [rest-api-v1 §3](contracts/rest-api-v1.md#3-errors--rfc-9457-problemdetails); endpoints map to ProblemDetails |
| Unexpected | Global exception handler → 500 `server.error`, logged with traceId; no stack traces to clients |
| DB constraint | `SQLITE_CONSTRAINT_UNIQUE` on claims → 409 conflict codes (never 500) |
| MQTT rejects | Logged with reason code + deviceId, counted; no payload dump beyond IDs |
| Logging | Structured (`ILogger` message templates), correlation via traceId; no names/emails/titles/passwords |
| Health | `/health/live` (no checks, plain text) and `/health/ready` (`sqlite` + `mqtt` checks, tag `ready`; JSON `{status, checks{sqlite, mqtt}}`, no internals), 200/503 — [rest-api-v1 §4](contracts/rest-api-v1.md#4-health-endpoints-operational-outside-apiv1) |

## 5. Testing split

| Level | Scope | Tooling | Runs |
|---|---|---|---|
| Unit | Domain policies (window, ghost classification, Eco rules, caps) | xUnit (version UNVERIFIED) + FakeTimeProvider | every push |
| Module integration | Use cases + EF on **file-based temp SQLite** | xUnit | every push |
| API integration | HTTP + SignalR via `WebApplicationFactory`; authZ; ProblemDetails; concurrency US-005-AC3 | xUnit, SignalR .NET client | every push |
| Architecture | Dependency rules D1–D6, no `DateTime.UtcNow` | NetArchTest/ArchUnitNET (UNVERIFIED) | every push |
| Contract | MQTT JSON Schemas, SignalR/REST fixtures, OpenAPI diff | schema validator, snapshots | every push |
| Simulator | Scenario timing/determinism, schema conformance | pytest | every push |
| Frontend | Components/services; board reducer (sequence rules C1–C6) | Angular default test runner (UNVERIFIED for v22) | every push |
| Smoke / e2e | `podman compose up -d` + `wait-healthy` + run "ghost-booking" scenario + assert via REST/SignalR | scripts in CI (GitHub Actions) | PR + main |

MQTT broker in .NET tests: adapter logic tested with an in-memory message source; broker-level ACL tested in compose smoke (Testcontainers+Podman unverified, TR-07).

## 6. Contract versioning

| Rule | Detail |
|---|---|
| IDs | `<kind>:<name>@v<major>`; listed in [contracts/README.md](contracts/README.md) |
| Compatible change | Add optional field / endpoint / message → same major, changelog entry, consumers notified |
| Breaking change | New major: `/api/v2`, `/hubs/v2/...`, new topic version segment; new contract file; old major kept until consumers migrate |
| Approved contracts | Never edited silently; changes via contract revision note or ADR |
| Code mirrors | Backend DTOs in module `Contracts/`; SPA types in `src/frontend/src/app/contracts/` named after the contract ID |

## 7. Frontend conventions (architecture level)

| Rule | Detail |
|---|---|
| State | Signals-based stores per feature; board store applies SignalR messages by `sequence` |
| API access | Typed services per contract; HTTP interceptor maps ProblemDetails `detail` to UI messages |
| Real-time | One `HubConnection` service with automatic reconnect + REST resync |
| Accessibility | Unknown/stale never color-only (US-009-AC3) |
| Node | Version from `.nvmrc` only ([ADR-0008](decisions/ADR-0008-frontend-toolchain.md)) |

## 8. Definition of architectural compliance (review checklist)
- [ ] No new cross-module reference outside overview §3 arrows.
- [ ] Business rule implemented in its owning module, adapters thin.
- [ ] `TimeProvider` used; UTC stored.
- [ ] Unknown never treated as Vacant/free (BR-016).
- [ ] Sensor-derived output carries evidence class (BR-018).
- [ ] Contract change reflected in contract doc + tests.

## 9. ITER-00 implementation notes (ITER-00-A1, 2026-11-27)

Versions marked UNVERIFIED could not be checked offline; the implementing developer verifies them on first restore/install and records the resolved version in `docs/engineering/technology-baseline.md`. Pin exact versions (no floating ranges) once resolved.

| Area | Choice | Version | Status |
|---|---|---|---|
| .NET SDK | `global.json` at `src/backend/` with `rollForward: latestFeature` | `10.0.302` | Verified locally (technology-baseline) |
| Target framework | `net10.0`; ASP.NET Core Minimal APIs; EF Core SQLite provider | 10.0.x (match SDK band) | UNVERIFIED patch |
| MQTT client | MQTTnet (managed reconnect implemented in the adapter `BackgroundService`; do not depend on removed `ManagedClient`) | major **5.x** | UNVERIFIED |
| Health checks | `Microsoft.Extensions.Diagnostics.HealthChecks` (in shared framework) + EF/SQLite custom `sqlite` check | framework | — |
| Unit/integration tests | xUnit v3 (`xunit.v3`) + `Microsoft.AspNetCore.Mvc.Testing` (WebApplicationFactory) + `Microsoft.Extensions.TimeProvider.Testing` | xUnit v3 latest; others 10.0.x | UNVERIFIED (fallback xUnit 2.9.x if v3 runner issues) |
| Architecture tests | **NetArchTest.eNhancedEdition** (one library only; ArchUnitNET not used) | latest | UNVERIFIED |
| JSON Schema in .NET adapter tests | `JsonSchema.Net` (draft 2020-12) | latest | UNVERIFIED |
| Node | Newest Node **LTS** supported by the chosen Angular 22.x (expected **24.x LTS**), pinned in `src/frontend/.nvmrc`, `engines`, `packageManager`, CI, Containerfile. Node 23.6.0 must not be used | 24.x | UNVERIFIED — check angular.dev/reference/versions |
| Angular | Angular CLI 22.x (`ng new` with standalone, signals, zoneless default if offered); `@microsoft/signalr` not needed in ITER-00 | 22.2.x | UNVERIFIED until `ng new` |
| Frontend tests | Default runner generated by `ng new` for v22 (do not swap) | per CLI | UNVERIFIED |
| Python | CPython **3.14** (container base `python:3.14-slim`; local 3.14.10) | 3.14 | Local verified; image tag UNVERIFIED |
| Simulator libs | `paho-mqtt` **2.x** (use `CallbackAPIVersion.VERSION2`, MQTT 3.1.1), `jsonschema` 4.x (Draft202012Validator, schemas read from `docs/architecture/contracts/schemas/`), `pytest` 8.x; optional `PyYAML` 6.x for scenario files | as listed | UNVERIFIED |
| Broker | `docker.io/library/eclipse-mosquitto:2.x` pinned by digest | 2.x | UNVERIFIED |

ITER-00 conventions (binding):
- Seed data (rooms, devices, MQTT usernames): [seed-data.md](seed-data.md) only.
- ITER-00 modules: Host, BuildingBlocks, Identity, Rooms, DeviceIntegration. Device list D1 lives in DeviceIntegration (`Contracts/IDeviceQueries`); it reads room IDs from the registry, not via Rooms internals.
- MQTT adapter in ITER-00: subscribes to `spacepulse/v1/aau/devices/+/status` and `…/+/telemetry` (QoS 1), validates per contract, updates device `lastSeenUtc`/`softwareVersion`/last status; occupancy derivation is ITER-01+. Rejections logged with reason code.
- Config keys: `ConnectionStrings:SpacePulse` (SQLite file on the compose volume), `SpacePulse:Mqtt:{Host,Port,Username,Password,ClientId}`, `SpacePulse:Security:AllowedOrigin` (required; stack default `http://localhost:8080`), `SpacePulse:Timers:StaleThresholdSeconds` (default 30), `SpacePulse:DemoUsers:*` (ADR-0007).
- Cookie and test base address: see [ADR-0007 revision note](decisions/ADR-0007-demo-authentication.md#revision-note--2026-11-27-iter-00-a1-clarification-decision-unchanged).
- Backend runtime image must contain a probe for the compose healthcheck (`aspnet` images do not ship `curl`); devops-engineer chooses (e.g. install `curl`, or a tiny `--healthcheck` mode of the app).
