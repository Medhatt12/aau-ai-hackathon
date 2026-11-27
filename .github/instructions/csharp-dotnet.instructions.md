---
name: 'C# and .NET'
description: 'Conventions for C#, ASP.NET Core, EF Core, SignalR and background services.'
applyTo: '**/*.cs, **/*.csproj, **/*.props, **/*.targets, **/appsettings*.json, **/*.sln, **/*.slnx'
---
# C# / .NET conventions

Verify the target framework in the project files before using version-specific APIs. Procedures: `dotnet-development`, `entity-framework`, `real-time-communication` skills.

**Project setup**
- `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` (or a centrally managed equivalent in `Directory.Build.props`).
- Central package management (`Directory.Packages.props`) once there is more than one project.

**Naming and organization**
- PascalCase for types/members, camelCase for locals/parameters, `_camelCase` for private fields, `I` prefix for interfaces, `Async` suffix for async methods.
- File-scoped namespaces matching folder structure; one public type per file.
- Organize by module and feature (vertical slice), not by technical type across the whole solution. A module exposes a small public API; internals are `internal`.

**Design**
- Prefer framework capabilities over custom abstractions (DI, options, `ProblemDetails`, `TimeProvider`, health checks, `IHostedService`).
- Business invariants live in the domain model, not in controllers/endpoints.
- No generic repository over EF Core unless the architect approves a concrete need.
- Records for immutable DTOs/value objects; `required` members for mandatory properties.

**Async and concurrency**
- Async all the way; never `.Result`/`.Wait()`; propagate `CancellationToken` to every I/O call.
- Use `TimeProvider` instead of `DateTime.UtcNow`; store UTC (`DateTimeOffset`).
- Handlers for at-least-once inputs (MQTT, retries) are idempotent. Protect state transitions with optimistic concurrency or transactions.
- `BackgroundService`: create a scope per unit of work via `IServiceScopeFactory`; catch and log per-iteration exceptions; honor the stopping token.

**Validation and errors**
- Validate at the boundary; return RFC 9457 problem details with stable error codes.
- Do not use exceptions for expected business outcomes; do not swallow exceptions; never return stack traces to clients.

**Security**
- Every endpoint and hub method has an explicit authorization policy (`[AllowAnonymous]` must be deliberate and justified).
- Scope every query by organization (global query filter or explicit filter) and verify object-level access.
- Secrets from configuration providers/user-secrets/environment; never in `appsettings*.json` committed values.

**Logging**
- `ILogger<T>` with structured message templates (no string interpolation in log calls); no secrets or personal data; correlation IDs for device commands.

**Testing**
- Unit tests for domain logic; integration tests with `WebApplicationFactory` for endpoints. Run `dotnet build`, `dotnet test`, `dotnet format --verify-no-changes`.

**Performance**
- `AsNoTracking()` for read-only queries; project to DTOs; avoid N+1; paginate collections; throttle high-frequency SignalR broadcasts.
