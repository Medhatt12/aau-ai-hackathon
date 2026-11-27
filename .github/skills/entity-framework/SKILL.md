---
name: entity-framework
description: EF Core procedure - DbContext per module or shared with schemas, Fluent configuration via IEntityTypeConfiguration, owned types and value objects, global query filters for tenancy, optimistic concurrency tokens, migrations workflow (add, review generated SQL, idempotent scripts, never edit applied migrations, approval for destructive changes), no repository wrapper without justification, AsNoTracking reads, avoiding N+1, compiled/split queries only when measured, transactions, and testing with SQLite in-memory vs the real provider. Use when mapping entities, creating or reviewing migrations, writing or optimizing EF Core queries, handling concurrency conflicts, or setting up data-access tests. Not for choosing the schema itself (use database-design).
argument-hint: <task-id or entity/migration name>
---

# Entity Framework Core Data Access

## Purpose

Translate an approved data design into EF Core mappings, safe migrations and efficient queries. It prevents the frequent failures: unreviewed destructive migrations, tenant data leaks via missing filters, lost updates without concurrency tokens, and N+1 queries hidden behind navigation properties. Typical agents: `dotnet-developer`, `database-engineer`, `code-reviewer`.

## When to use

- Adding/changing an entity, value object or relationship mapping.
- Creating, reviewing or squashing a migration.
- Writing a query on a hot path or fixing a performance/concurrency finding.

Do not use for:
- Deciding tables, keys, constraints, retention → `database-design`.
- Endpoint/handler structure → `dotnet-development`.

## Prerequisites

- Approved data design (from `database-design`) and ADRs on DbContext layout.
- EF Core version and provider from project files; check the official docs for that version. Baseline: [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- `dotnet-ef` tool available (local tool manifest preferred: `dotnet tool restore`).
- Unknown DbContext layout: inspect existing modules; follow what exists; record the assumption.

## Procedure

1. **Context layout.** Follow the repo ADR: either one `DbContext` per module (own schema/table prefix via `HasDefaultSchema` where the provider supports schemas; SQLite does not — use table prefixes) or a shared context. A module never queries another module's entities.
2. **Configuration.** One `IEntityTypeConfiguration<T>` per entity, applied with `ApplyConfigurationsFromAssembly`. Configure keys, required/max lengths, indexes, unique constraints, `HasCheckConstraint`, FK delete behavior explicitly — no reliance on conventions for anything the design specifies.
3. **Value objects.** Map with owned types (`OwnsOne`) or complex types/value converters per the EF version; keep invariants in the type's constructor. Map enums to strings when readability/stability matters.
4. **Tenancy.** Apply `HasQueryFilter(e => e.OrganizationId == _tenant.OrganizationId)` to every tenant-owned entity; set `OrganizationId` on insert in `SaveChanges` interception or the handler. `IgnoreQueryFilters()` only in audited admin/background code with a comment explaining why.
5. **Concurrency.** Add a concurrency token on aggregates updated by multiple actors (row version; on SQLite use an app-managed `Guid`/`long` token marked `IsConcurrencyToken()`). Catch `DbUpdateConcurrencyException` → `409` or retry per spec. Catch unique-constraint `DbUpdateException` for business conflicts (double booking) and map to a domain conflict.
6. **Queries.** Read paths use `AsNoTracking()` and project to DTOs with `Select` (no entity graphs to the API). Load related data in the same query (projection or `Include`); never iterate and query per item. Paginate with `OrderBy` + keyset or `Skip/Take` and a stable order. Use `AsSplitQuery`, compiled queries or raw SQL only after measuring (log SQL, time it).
7. **Transactions.** `SaveChanges` is atomic per call; use an explicit transaction only when multiple `SaveChanges` or raw SQL must commit together, created via `Database.BeginTransactionAsync(ct)` and respecting the provider's execution strategy.
8. **Repository pattern.** Use `DbContext` directly in handlers; add a repository/specification only for a documented reason (aggregate loading rules reused in many places, or swapping storage).
9. **Create the migration.**
   `dotnet ef migrations add <VerbNoun> --project <Infra> --startup-project <Api> --context <Ctx>`
   Name by intent (`AddBookingOverlapGuard`).
10. **Review generated code and SQL.** `dotnet ef migrations script <From> <To> --idempotent -o <path>` and read it: watch for `DROP COLUMN/TABLE`, table rebuilds on SQLite, data loss on type change, renamed columns emitted as drop+add (fix with `RenameColumn`). Data backfills go into the migration explicitly.
11. **Destructive changes** (drop, narrowing type, non-null without default on populated table): stop and request human approval via the orchestrator; prefer expand → migrate data → contract over multiple releases.
12. **Never edit an applied migration** (anything merged or applied to a shared DB); add a new one. Keep the model snapshot in sync (`dotnet ef migrations has-pending-model-changes` where available).
13. **Tests.** Fast tests: SQLite in-memory (`DataSource=:memory:` with the connection kept open) — not the EF InMemory provider, which ignores constraints and transactions. Use the real target provider (e.g. Testcontainers for PostgreSQL) for provider-specific SQL, constraints and concurrency tests.

## Engineering checklist

- [ ] Every entity has an explicit `IEntityTypeConfiguration`.
- [ ] Tenant-owned entities have a query filter; any `IgnoreQueryFilters` is justified in a comment.
- [ ] Multi-writer aggregates have a concurrency token; conflict path tested.
- [ ] Read queries use `AsNoTracking` + projection; no per-row queries in loops.
- [ ] Migration named by intent; generated SQL reviewed and attached; no destructive op without approval.
- [ ] No applied migration modified; snapshot consistent; no pending model changes.
- [ ] Tests use SQLite in-memory or real provider, not EF InMemory, for constraint behavior.

## Common mistakes

- **EF InMemory provider in tests** → unique/FK/check constraints silently pass; use SQLite in-memory or Testcontainers.
- **Lazy loading in a loop** (N+1) → projection or `Include`; enable SQL logging to spot it.
- **Returning tracked entities from endpoints** → over-posting, cycles, leaks; project to DTOs.
- **Column rename produced as drop + add** → edit the new migration to `RenameColumn` before applying.
- **`EnsureCreated()` in app startup alongside migrations** → incompatible; use `Migrate()` (or scripts) only.
- **Forgetting `ct`** on `ToListAsync`/`SaveChangesAsync` → pass the request `CancellationToken`.
- **Global filter bypassed by raw SQL** → add the tenant predicate manually and test it.

## Output contract

- Configuration classes, migration files (`<timestamp>_<Name>.cs` + designer + updated snapshot) and tests in allow-listed paths.
- Reviewed idempotent SQL script attached to the completion report (path or excerpt), with a statement: "destructive operations: none" or the approval reference (`DEC-###`).
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md).

## Verification

```bash
dotnet tool restore
dotnet build --nologo
dotnet ef migrations list --project <Infra> --startup-project <Api>
dotnet ef migrations script --idempotent --project <Infra> --startup-project <Api> -o artifacts/migrations.sql
dotnet test --nologo
```

- Apply to an empty DB and to a DB at the previous migration; both succeed.
- Enable `LogTo`/sensitive-off SQL logging in a test to confirm one query per read path.

## References

- EF Core: https://learn.microsoft.com/ef/core/
- Migrations: https://learn.microsoft.com/ef/core/managing-schemas/migrations/
- Global query filters: https://learn.microsoft.com/ef/core/querying/filters
- Concurrency conflicts: https://learn.microsoft.com/ef/core/saving/concurrency
- Testing strategy: https://learn.microsoft.com/ef/core/testing/
- SQLite provider limitations: https://learn.microsoft.com/ef/core/providers/sqlite/limitations
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
