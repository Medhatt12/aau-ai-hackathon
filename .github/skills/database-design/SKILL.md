---
name: database-design
description: Procedure for designing a relational schema - entities and relationships, normalization vs deliberate denormalization, key strategy (GUID v7 vs integer), unique/foreign-key/check constraints, database-level prevention of overlapping reservations (double booking), indexes for critical queries, organization (tenant) isolation columns, telemetry time-series retention and downsampling, seed data, SQLite limitations and a migration path to PostgreSQL. Use when adding or changing tables, columns, keys, constraints or indexes; when modeling a new domain aggregate; when designing time-series/telemetry storage; or when a review flags data-integrity or query-performance issues. Not for EF Core mapping/migration mechanics (use entity-framework).
argument-hint: <feature ID or aggregate name, e.g. FEAT-014 or Booking>
---

# Relational Database Design

## Purpose

Produce a schema where invariants that must never break are enforced by the database, not only by application code, and where critical queries are indexed. It also makes the limits of the MVP store (SQLite) explicit and keeps the path to a server database (PostgreSQL) open. Typical agents: `database-engineer` (owner), `architect` (approves data model changes), `dotnet-developer`, `code-reviewer`.

## When to use

- New aggregate/table, new relationship, new constraint or index.
- Invariants with concurrency risk (double booking, unique check-in, one active session per device).
- Storing high-volume telemetry (occupancy, CO₂, power) with retention.

Do not use for:
- `DbContext` configuration, `dotnet ef` migrations, query code → `entity-framework`.
- SQL file conventions → `.github/instructions/sql-database-migrations.instructions.md`.

## Prerequisites

- Feature spec + business rules (`BR-###`), architecture overview and data-related ADRs, existing schema/migrations.
- Database engine and version from the repository; baseline in [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- Query inventory: the top read/write paths with expected volume (ask the architect or infer from specs; record assumptions).
- A schema change that affects module ownership or a public contract requires an ADR by the `architect` — report `BLOCKED` until it exists.

## Procedure

1. **List entities and invariants.** For each aggregate write: identity, attributes, owning module, lifecycle states, and invariants labeled *DB-enforced* or *app-enforced* with a reason.
2. **Normalize to 3NF**, then denormalize only for a measured or clearly critical read path (e.g. cached "current occupancy" per room). Record every denormalization with its source of truth and refresh mechanism.
3. **Choose keys.** Default: surrogate GUID (time-ordered v7 when generated in app, for index locality) for entities exposed in APIs/events or created offline/distributed; integer identity acceptable for internal lookup tables. Never expose sequential integers if enumeration is a risk. Add natural-key `UNIQUE` constraints alongside surrogates (e.g. `(organization_id, room_code)`).
4. **Add constraints.** `NOT NULL` by default; `FOREIGN KEY` with explicit `ON DELETE` (prefer `RESTRICT`; `CASCADE` only for owned children); `CHECK` for ranges and state (`end_utc > start_utc`, `capacity > 0`, enum text values); `UNIQUE` for business identity.
5. **Prevent overlapping reservations at DB level.** Pick one and document it:
   - *Slot table*: fixed granularity slots with `UNIQUE (room_id, slot_start_utc)`; a booking inserts all its slots in one transaction.
   - *Serialized check*: overlap query + insert inside a transaction that takes the write lock first (SQLite `BEGIN IMMEDIATE`; verify how the data provider opens transactions) or a `BEFORE INSERT/UPDATE` trigger that `RAISE(ABORT, ...)` on overlap of active bookings.
   - *Later (PostgreSQL)*: `EXCLUDE USING gist (room_id WITH =, tstzrange(start, end) WITH &&) WHERE (status = 'active')`.
   Overlap predicate: `existing.start < new.end AND new.start < existing.end` (half-open intervals). Released/cancelled bookings must not block.
6. **Tenant isolation.** Every tenant-owned table has `organization_id NOT NULL` + FK, included as the leading column of tenant-scoped unique constraints and indexes; application applies a global filter (see `entity-framework`). Cross-tenant joins are a defect.
7. **Index for critical queries.** For each query in the inventory, define the index (column order = equality columns, then range column). Typical: `(room_id, start_utc)` for availability, `(device_id, ts_utc)` for telemetry. Avoid indexing low-selectivity columns alone; every FK used in joins gets an index.
8. **Time-series telemetry.** Separate raw readings table (append-only, `(source_id, ts_utc)` key, UTC) from aggregate tables (e.g. 1-min/15-min/hourly rollups). Define retention per table (e.g. raw 7 days, rollups 1 year) and the job that downsamples then deletes in batches. Store units in the column name or a unit column; store quality/evidence flags (`SIMULATED` vs measured).
9. **Timestamps and money-like values.** UTC everywhere (`*_utc`); store energy as numeric with explicit unit; never floats for values that must sum exactly.
10. **Seed data.** Reference/lookup data via migrations (deterministic IDs). Demo/sample data via a separate, idempotent, environment-gated seeder — never in production migrations.
11. **SQLite reality check.** Single writer (enable WAL; keep transactions short; expect `SQLITE_BUSY` under load), limited `ALTER TABLE` (table rebuild for many changes), dynamic typing (enforce with `CHECK` or `STRICT` tables if supported), no native `DateTimeOffset`/decimal semantics (verify provider mapping and ordering). Avoid engine-specific features unless documented as replaceable.
12. **PostgreSQL path.** Keep names `snake_case` or consistent per repo, avoid SQLite-only functions in raw SQL, and list in the design what changes on migration (exclusion constraint, `timestamptz`, partitioning for telemetry).
13. **Document** the design (ERD in Mermaid `erDiagram`, constraints, indexes, retention) and hand it to the architect/developers.

## Engineering checklist

- [ ] Every invariant classified DB- vs app-enforced with reason.
- [ ] All FKs explicit with `ON DELETE` behavior and supporting index.
- [ ] Overlap prevention mechanism chosen, documented and covered by a concurrent-insert test.
- [ ] Tenant-owned tables have `organization_id` leading tenant-scoped indexes/uniques.
- [ ] Each critical query has a matching index; `EXPLAIN QUERY PLAN`/`EXPLAIN` shows it is used.
- [ ] Telemetry retention and downsampling defined with batch size.
- [ ] All timestamps UTC; units explicit.
- [ ] Demo seed data separated from reference data.
- [ ] SQLite limitations and PostgreSQL deltas listed.

## Common mistakes

- **Overlap check only in C#** → concurrent requests both succeed; enforce in DB (step 5).
- **Inclusive end times** (`<=`) → back-to-back bookings conflict; use half-open intervals.
- **One giant telemetry table with no retention** → disk growth and slow dashboards; rollups + retention.
- **`ON DELETE CASCADE` from organization to everything** → one mistake wipes history; use `RESTRICT` + soft delete where audit matters.
- **Storing local time** → DST bugs; store UTC, convert at the edge.
- **Index on every column** → slower writes; index only inventory queries.
- **Assuming SQLite enforces column types** → add `CHECK`/`STRICT`.

## Output contract

- Data design section for the feature: ERD (Mermaid), tables, keys, constraints, indexes, retention, seed strategy, SQLite limits, PostgreSQL deltas — delivered to the `architect` for inclusion in `docs/architecture/` (architect-owned) or as an ADR proposal using [adr.md](../../../docs/templates/adr.md).
- Migration implementation follows `entity-framework`.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with query plans as evidence.

## Verification

- Apply migrations to an empty database and to a copy with existing data; both succeed.
- Run the concurrent double-insert test: exactly one succeeds, the other fails with a constraint/conflict error.
- Capture `EXPLAIN QUERY PLAN` (SQLite) or `EXPLAIN` (PostgreSQL) for each critical query showing index use.
- Run the retention job against sample data; row counts before/after match the policy.

## References

- SQLite documentation: https://www.sqlite.org/docs.html
- SQLite ALTER TABLE limits: https://www.sqlite.org/lang_altertable.html
- SQLite WAL: https://www.sqlite.org/wal.html
- PostgreSQL documentation: https://www.postgresql.org/docs/
- EF Core: https://learn.microsoft.com/ef/core/
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [engineering-standards.md](../../../docs/engineering/engineering-standards.md), [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
