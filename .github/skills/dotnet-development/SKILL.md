---
name: dotnet-development
description: Procedure for implementing a backend vertical slice in an ASP.NET Core modular monolith - domain logic with tests first, application handler, endpoint, validation, authorization policies, ProblemDetails errors, CancellationToken propagation, TimeProvider, options pattern, structured logging, health checks, BackgroundService workers, concurrency and idempotency, and build/test/format verification. Use when implementing or changing a .NET API endpoint, domain rule, application service, hosted/background worker or module wiring; when a work assignment targets C# backend code; or when fixing backend review findings. Not for EF Core mapping/migrations (use entity-framework) or SignalR hubs (use real-time-communication).
argument-hint: <task-id or feature/story ID, e.g. ITER-01-T04 or FEAT-014>
---

# .NET Backend Vertical Slice Development

## Purpose

Deliver one backend capability end-to-end (domain → application → endpoint → tests) inside the correct module of an ASP.NET Core modular monolith, without leaking module internals or weakening security. The procedure makes time, cancellation, configuration, errors and background work explicit and testable. Typical agents: `dotnet-developer` (owner), `code-reviewer`, `security-engineer`, `qa-engineer`.

## When to use

- Implementing a user story or task that adds/changes an HTTP endpoint, domain rule or application handler.
- Adding a `BackgroundService` (e.g. MQTT ingestion, auto-release of no-show bookings in SpacePulse).
- Fixing `REV-*`, `SEC-*` or `QA-*` findings in backend code.

Do not use for:
- EF Core entity configuration, migrations, query tuning → `entity-framework`.
- Schema/constraint design → `database-design`.
- SignalR hubs and client push contracts → `real-time-communication`; endpoint/contract design → `api-design`.
- C# style rules → follow `.github/instructions/csharp-dotnet.instructions.md` (not repeated here).

## Prerequisites

- Work assignment with task ID, allow-list of files, AC IDs (`US-###-AC<n>`) and contract IDs (`http:<name>@v<major>`).
- Feature spec in `docs/product/features/`, contracts in `docs/architecture/contracts/`, relevant ADRs.
- .NET SDK matching the repository (`global.json` / project files); versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- If a contract or business rule is missing or ambiguous: inspect existing code and docs first, record the assumption in the completion report; if it changes a public contract or data model, stop and report `BLOCKED` to the orchestrator (architect decides).

## Procedure

1. **Locate the module.** Find the owning module (e.g. `Bookings`, `Occupancy`). Keep the slice inside it; cross-module calls go only through the module's public contract (interface, integration event or published query), never its `DbContext` or internal types.
2. **Read existing conventions.** Check whether the repo uses Minimal APIs (route groups, `TypedResults`) or controllers, the handler style, validation library and test framework. Follow them; do not introduce a second style.
3. **Write domain tests first.** Express each AC and business rule (`BR-###`) as unit tests against the domain model (invariants, state transitions, rejections). Inject `TimeProvider` (use `FakeTimeProvider` in tests); never call `DateTime.Now`/`UtcNow` in logic. Store and compare times in UTC.
4. **Implement domain logic** until tests pass. Invariants live in the entity/value object; return explicit results or throw domain exceptions per repo convention.
5. **Application handler.** Orchestrates load → domain call → persist → publish. Accepts `CancellationToken` and passes it to every async I/O call. Free of HTTP types.
6. **Endpoint.** Map the route exactly as the contract defines (path, verb, status codes, body). Validate input at the boundary (validator or endpoint filter) and return `ValidationProblem`. Map domain/application failures to RFC 9457 `ProblemDetails` with stable `type`/`title`; register `AddProblemDetails()` so unhandled errors never leak stack traces.
7. **Authorization.** Apply a named policy (`RequireAuthorization("…")` / `[Authorize(Policy=…)]`) on every non-public endpoint; enforce resource/tenant ownership in the handler (organization ID from claims, never from the request body). Deny by default.
8. **Configuration.** Bind settings with the options pattern (`AddOptions<T>().BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()`). No secrets in `appsettings*.json`; use user-secrets/environment variables.
9. **Logging and health.** Use `ILogger<T>` message templates with named placeholders (or the `LoggerMessage` source generator on hot paths); never log tokens or personal data. Add health checks for new dependencies (broker, DB), tagged for readiness vs liveness.
10. **Background work (if any).** Derive from `BackgroundService`; create a scope per iteration via `IServiceScopeFactory` to resolve scoped services; loop on `stoppingToken`; use `PeriodicTimer` (with `TimeProvider` where supported) for schedules; catch and log per-iteration exceptions so one failure does not stop the host; make work idempotent so a restart repeats safely.
11. **Concurrency and idempotency.** Protect check-then-act flows (e.g. double booking) with a DB constraint or concurrency token (see `entity-framework`); map conflicts to `409 Conflict`. Accept an idempotency key or natural key for retried commands (client retries, MQTT QoS 1 redelivery).
12. **Integration tests.** Use `WebApplicationFactory<Program>`: success, validation error, 401/403, conflict, not found, cancellation where relevant.
13. **Verify locally** (see Verification) and write the completion report.

## Engineering checklist

- [ ] Changes only in allow-listed files; no cross-module internal references.
- [ ] Every AC ID maps to at least one named test.
- [ ] No `DateTime.Now/UtcNow` in domain/application code; `TimeProvider` injected.
- [ ] Every async method takes and forwards `CancellationToken`; no `.Result`/`.Wait()`.
- [ ] Errors are `ProblemDetails`; status codes match the contract.
- [ ] Every non-public endpoint has an authorization policy and a tenant/ownership check.
- [ ] Options validated on start; no secrets committed.
- [ ] Background services use scopes, honor `stoppingToken`, survive a single failing iteration.
- [ ] Race-prone writes protected by constraint/concurrency token, with a test for the conflict path.
- [ ] `dotnet build` has zero new warnings; `dotnet test` and `dotnet format --verify-no-changes` pass.

## Common mistakes

- **Injecting a scoped `DbContext` into a singleton `BackgroundService`** → captive dependency; create a scope per unit of work.
- **Business rules in the endpoint lambda** → move to domain; endpoint only maps.
- **`catch (Exception) { return Ok(); }`** → let exception middleware produce ProblemDetails, or map known failures explicitly.
- **Checking availability then inserting without a constraint** → both concurrent requests pass; add a unique/concurrency guard and handle the conflict.
- **Trusting `organizationId` from the request body** → derive it from the authenticated principal.
- **Tests that `Task.Delay` to wait for time** → advance `FakeTimeProvider`.
- **Logging `OperationCanceledException` on shutdown as an error** → treat cancellation via `stoppingToken` as normal exit.
- **Changing a contract shape "slightly"** → contracts are architect-owned; propose a change instead.

## Output contract

- Source and test changes inside the allow-listed paths only.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md): status `READY_FOR_REVIEW` or `BLOCKED`; files changed; actual commands and actual results (`PASSED`/`FAILED`/`NOT_RUN` with reason); AC status per AC ID; assumptions; contract IDs used.
- Proposed contract/architecture changes go to the orchestrator as a request, never applied silently.

## Verification

Run from the solution root and paste result excerpts into the completion report:

```bash
dotnet build --nologo
dotnet test --nologo
dotnet format --verify-no-changes
```

- Exercise the endpoint once (HTTP file, curl or integration test) and record the status code and the ProblemDetails body of one error case.
- Reviewer checks: AC→test traceability, authorization on each new route, time/cancellation rules, criteria in [quality-gates.md](../../../docs/engineering/quality-gates.md) and [definition-of-done.md](../../../docs/engineering/definition-of-done.md).

## References

- ASP.NET Core: https://learn.microsoft.com/aspnet/core/
- Minimal APIs: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis
- Error handling / ProblemDetails: https://learn.microsoft.com/aspnet/core/fundamentals/error-handling
- Options pattern: https://learn.microsoft.com/aspnet/core/fundamentals/configuration/options
- Hosted services: https://learn.microsoft.com/aspnet/core/fundamentals/host/hosted-services
- Health checks: https://learn.microsoft.com/aspnet/core/host-and-deploy/health-checks
- Integration tests: https://learn.microsoft.com/aspnet/core/test/integration-tests
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [engineering-standards.md](../../../docs/engineering/engineering-standards.md), [quality-gates.md](../../../docs/engineering/quality-gates.md), [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
