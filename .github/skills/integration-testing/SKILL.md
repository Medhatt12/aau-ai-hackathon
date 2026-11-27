---
name: integration-testing
description: Backend integration testing with the real host (WebApplicationFactory), a real SQLite database with migrations applied, a real MQTT broker via Testcontainers when a container runtime (Podman) is available, MQTT ingestion tests driven by shared contract fixtures, SignalR hub tests with a real client, and contract/schema tests shared with the device simulator. Use when a change touches persistence, HTTP endpoints, MQTT ingestion, SignalR notifications, DI wiring or a technical contract, or when Gate F evidence for component wiring is needed.
argument-hint: <FEAT-### or contract-id>
---

# Integration Testing

## Purpose

Prove that components work together through their real infrastructure — database, broker, hub, HTTP pipeline — rather than through mocks. Integration tests catch wiring, serialization, migration and contract drift defects that unit tests cannot.

## When to use

- A story changes EF Core mappings/migrations, endpoints, MQTT topics/payloads, SignalR hubs or DI configuration (`dotnet-developer`, `database-engineer`, `iot-engineer`).
- A contract (`mqtt:telemetry@v1`, `http:bookings@v1`, `signalr:occupancy@v1`) is created or changed — producers and consumers (incl. `python-developer` simulator) share fixtures.
- `qa-engineer` / `integration-engineer` need component-level evidence for Gates E/F.
- Do not use for: pure logic (`automated-testing`), browser journeys (`end-to-end-testing`), whole-stack release checks (`release-validation`).

## Prerequisites

- Contracts in `docs/architecture/contracts/<kind>-<name>-v<major>.md` with example payloads.
- Test project referencing the host (`Microsoft.AspNetCore.Mvc.Testing`), the repo's test framework, and — if used — Testcontainers. Versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- Container runtime check: `podman info` (and `podman machine list` on Windows/macOS). Testcontainers talks to the Docker-compatible API, so point `DOCKER_HOST` at the Podman API socket/pipe (see `podman machine inspect`), and disable the Ryuk reaper (`TESTCONTAINERS_RYUK_DISABLED=true`) if it fails under rootless Podman. Record the configuration as an assumption until it has been verified. If unavailable, broker-dependent tests are `NOT_RUN` (see step 6).

## Procedure

1. **Create a custom `WebApplicationFactory<Program>`** that overrides configuration via `ConfigureWebHost`/`ConfigureTestServices`: test connection string, broker host/port, fake `TimeProvider`, disabled external calls. Never point at developer or shared databases.
2. **Use real SQLite.** Either a unique temp file per test class, or in-memory with a single `SqliteConnection` opened before the context is created and kept open for the test lifetime (closing it destroys the database). Apply migrations with `Database.Migrate()` — not `EnsureCreated()` — so migrations are tested.
3. **Seed via the application** (API or domain services) or via builders; avoid raw SQL that bypasses invariants.
4. **HTTP tests:** use `factory.CreateClient()`; assert status code, problem-details shape, and persisted state by querying through a fresh scope.
5. **MQTT broker tests (container runtime available):** start Eclipse Mosquitto with Testcontainers (generic container, mapped port, minimal config file for anonymous or test credentials), wait for the port, inject the mapped port into the factory configuration.
6. **Container runtime unavailable:** do not replace the broker with a mock and call it integration-tested. Mark broker tests skipped via an explicit environment condition, report them `NOT_RUN` with reason, and ensure CI runs them.
7. **MQTT ingestion tests:** publish payloads loaded from shared contract fixtures (e.g. `contracts/fixtures/mqtt/telemetry.v1/*.json`) with a test MQTT client; await the observable effect (DB row, hub message) with a bounded polling helper — no fixed sleeps. Include invalid, duplicate, out-of-order and unknown-device payloads.
8. **SignalR hub tests:** build a `HubConnection` using the factory's server handler (`HttpMessageHandlerFactory = _ => server.CreateHandler()`), subscribe, trigger the domain event, await the message with a timeout, assert payload against the contract.
9. **Contract/schema tests:** validate fixtures against the contract schema in both .NET and the Python simulator test suite, so producer and consumer fail together on drift.
10. **Isolate and clean up:** unique database per test class (or transaction rollback), unique MQTT client IDs and topic prefixes per test, dispose factory/containers via fixtures (`IAsyncLifetime`/class fixtures).
11. **Tag** integration tests (e.g. `Category=Integration`) so CI can run them as a separate job; record actual command and result.

## Engineering checklist

- [ ] Migrations applied via `Migrate()` in tests; a test fails if the model has pending changes.
- [ ] No production/shared connection strings or brokers referenced.
- [ ] Broker tests use a real Mosquitto container or are reported `NOT_RUN`.
- [ ] MQTT and SignalR tests use contract fixtures and assert against contract fields.
- [ ] Negative payload cases covered (malformed, unknown device, duplicate, stale timestamp).
- [ ] No fixed sleeps; all waits bounded and condition-based.
- [ ] Tests pass when run in parallel and in random order.

## Common mistakes

- Using the EF Core in-memory provider and calling it integration testing → use SQLite with migrations.
- Opening and closing the in-memory SQLite connection per context → keep one open connection per test database.
- `EnsureCreated()` instead of `Migrate()` → migration defects go unnoticed.
- Reporting broker tests as passed when the container runtime was missing → `NOT_RUN` with reason.
- Hard-coded port 1883 → use the container's mapped port.
- Hand-written payloads in each test that drift from the contract → load shared fixtures.
- `await Task.Delay(2000)` for SignalR messages → await a `TaskCompletionSource` with timeout.

## Output contract

- Tests in the repo's integration test project; shared fixtures under the contract fixture folder agreed with `architect`.
- Completion report ([completion-report.md](../../../docs/templates/completion-report.md)) lists: command, environment (Podman yes/no, DOCKER_HOST value), counts, and each check as `PASSED` | `FAILED` | `NOT_RUN` (with reason).
- Contract gaps found → reported to `architect` as a finding, not silently patched in tests.

## Verification

- `dotnet test --filter Category=Integration` passes locally with Podman and in CI.
- Temporarily breaking a contract field in a fixture makes both .NET and Python contract tests fail.
- `podman ps -a` shows no leftover test containers after the run.

## References

- https://learn.microsoft.com/aspnet/core/test/integration-tests
- https://learn.microsoft.com/ef/core/testing/
- https://learn.microsoft.com/aspnet/core/signalr/dotnet-client
- https://testcontainers.com/
- https://mosquitto.org/documentation/
- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gates E and F
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
