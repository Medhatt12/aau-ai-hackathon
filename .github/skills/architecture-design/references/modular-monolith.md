# Modular Monolith Guide

Reference for the [architecture-design](../SKILL.md) skill. Default backend style: one deployable, strongly separated modules that could be extracted later without rewriting their internals.

## 1. Module = bounded context

- One module per bounded context identified in `domain-modeling` (e.g., Booking, Occupancy, Energy, Gamification, Notifications).
- A module owns: its domain model, its use cases, its persistence (tables/schema), its public API, and the events it publishes.
- Name modules after business capabilities, never after technical layers ("Services", "Data", "Common").
- A "Shared Kernel" is limited to truly stable primitives (IDs, clock abstraction, `Result` type). Business concepts never go there.

## 2. Suggested solution layout (.NET)

```text
src/
  Host/                         # composition root: Program.cs, DI wiring, middleware, endpoint mapping
  Modules/
    Booking/
      Booking.Contracts/        # PUBLIC: query interfaces, DTOs, integration event types
      Booking.Core/             # INTERNAL: domain + application (use cases)
      Booking.Infrastructure/   # INTERNAL: EF Core DbContext, repositories, adapters
    Occupancy/ ...
  BuildingBlocks/               # technical only: event dispatcher abstraction, outbox (if justified)
tests/
  Architecture.Tests/           # boundary rules
  Modules/Booking.Tests/ ...
```

A smaller variant (one project per module with `internal` visibility and a `Contracts` namespace) is acceptable for hackathon profiles; enforce boundaries with architecture tests instead of project references.

## 3. Public API per module

- Other modules may use only `<Module>.Contracts`: synchronous query/command interfaces (in-process calls) and integration event types.
- Contracts expose DTOs, never domain entities or `DbContext`.
- Keep the public surface small; every public type is a compatibility promise.
- HTTP endpoints are the module's external API and follow `api-design`; they are mapped by the module (e.g., an `IEndpointRouteBuilder` extension) and registered in Host.

## 4. Data ownership

- Each module has its own `DbContext` and, where the provider supports it, its own schema or table prefix (SQLite: table prefix such as `booking_`).
- **No cross-module table access**: no joins, foreign keys or queries across module tables. Store the foreign ID as a plain value (e.g., `RoomId`) and fetch details via the owning module's contract or a local read model fed by events.
- Migrations are per module and applied in a deterministic order at startup or by a deployment step.
- Reporting/analytics that need many modules use read models built from events, not shared queries.

## 5. Communication between modules

| Need | Mechanism |
|---|---|
| Ask for data now, consistent read | Synchronous call through `<Module>.Contracts` interface |
| Tell others something happened | In-process integration event (see `event-driven-design`) |
| Long-running, cross-module workflow | Explicit process manager in the owning module, driven by events |

- Domain events stay inside the module; translate to integration events at the module boundary.
- In-process event handlers must be idempotent; decide explicitly whether a handler runs in the same transaction (rarely) or after commit (default).
- Use an outbox only when a lost event after commit is unacceptable and a crash window is realistic (see `event-driven-design`).

## 6. Enforcing boundaries

1. **Project references**: `X.Core` and `X.Infrastructure` are referenced only by `X.*` and `Host`. Other modules reference only `X.Contracts`.
2. **Visibility**: make internals `internal`; use `InternalsVisibleTo` only for the module's own tests.
3. **Architecture tests** (run in CI), e.g. with NetArchTest or ArchUnitNET:
   - Types in `Booking.Core` do not depend on `Occupancy.Core` / `Occupancy.Infrastructure`.
   - `*.Core` does not depend on `Microsoft.EntityFrameworkCore`, ASP.NET Core or MQTT client libraries.
   - Only `*.Infrastructure` and `Host` reference infrastructure packages.
   - `*.Contracts` depends on nothing but BuildingBlocks/primitive packages.
4. **Review rule**: the code-reviewer rejects (`MAJOR`) any new cross-module reference not in the dependency rules of `docs/architecture/overview.md`.

Verify the test library and its API against the version used in the repository before writing tests.

## 7. Cross-cutting concerns

- Authentication/authorization, logging, correlation IDs, validation and problem-details mapping live in Host/BuildingBlocks middleware, configured once.
- Background jobs (e.g., auto-release timers) belong to the module that owns the rule.
- External adapters (MQTT ingestion, SignalR hubs) are thin: they translate protocol messages into module commands/events and contain no business rules.

## 8. When to extract a service

Extract a module into its own deployable only when at least one is demonstrated with evidence and recorded in an ADR:

- Independent scaling need measured (not predicted) for that module.
- Different availability/latency requirement that the monolith cannot meet.
- Different release cadence or ownership by a separate team.
- Different runtime/technology requirement (e.g., Python ML inference).
- Security isolation requirement (separate trust zone).

Before extraction, the module must already have: its own data, contract-only dependencies, and integration events instead of in-process calls for notifications. Then the extraction swaps the in-process transport for HTTP/messaging behind the same contract.

## 9. Smells

- A module that every other module depends on ("Common", "Core") -> split or move concepts to their owning context.
- Contracts leaking entities or EF types -> introduce DTOs.
- Chatty synchronous calls between two modules -> boundary is probably wrong; revisit `domain-modeling`.
- Cyclic dependencies between modules -> break with events or move the responsibility.

## References

- NetArchTest: https://github.com/BenMorris/NetArchTest
- ArchUnitNET: https://github.com/TNG/ArchUnitNET
- EF Core: https://learn.microsoft.com/ef/core/
- .NET architecture guides: https://learn.microsoft.com/dotnet/architecture/
