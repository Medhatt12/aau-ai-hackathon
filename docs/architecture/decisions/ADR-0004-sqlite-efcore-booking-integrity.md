# ADR-0004: SQLite + EF Core; slot-claim guard against double booking

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect + database-engineer (human: engine choice) |
| Related | BR-003, BR-006, BR-007, US-005-AC3, [domain-model.md](../domain-model.md) |

## Context
BR-006 requires no overlapping active bookings per room, enforced in backend **and** DB, safe under 10 concurrent requests. SQLite has no exclusion constraints and no row locks (single writer). BR-003 aligns bookings to 15-min boundaries; max 4 h ⇒ ≤ 16 slots per booking.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. **Slot-claim table** with UNIQUE index + IMMEDIATE transaction (chosen) | True DB constraint; simple; also covers per-user overlap (BR-007) | ≤ 16 extra rows per booking; claims must be removed on terminal transitions |
| B. Overlap check in app inside IMMEDIATE tx only | No extra table | Not a DB-level guarantee; bypassable by other writers |
| C. SQLite trigger `RAISE(ABORT)` on overlap | DB-level | Trigger logic hidden from EF, harder to test/migrate |
| D. PostgreSQL + exclusion constraint | Native | New infrastructure; not needed for demo scale |

## Decision
- SQLite file on a volume, WAL journal, busy timeout ≥ 5 s; EF Core (Microsoft.Data.Sqlite) with one `DbContext` per module.
- Tables `booking_room_slot_claims(RoomId, SlotStartUtc, BookingId)` **UNIQUE(RoomId, SlotStartUtc)** and `booking_user_slot_claims(UserId, SlotStartUtc, BookingId)` **UNIQUE(UserId, SlotStartUtc)**.
- Create booking = one transaction started as `BEGIN IMMEDIATE` (Microsoft.Data.Sqlite `BeginTransaction(deferred: false)` — semantics UNVERIFIED for pinned version): validate rules, count active future bookings (≤ 5), insert booking + claims for every 15-min slot in `[start, end)`, commit.
- Unique violation (`SQLITE_CONSTRAINT`, extended code 2067) → 409 `booking.room-conflict` or `booking.user-overlap`.
- Invariant: **claims exist iff booking is active.** Transition to `Cancelled`, `AutoReleased`, `ReleasedEarly` deletes the booking's claims in the same transaction (past slots are unbookable anyway by BR-005). `Completed` claims are purged by a daily job.
- Times stored as UTC `INTEGER` ticks/unix-ms (sortable; avoids EF SQLite `DateTimeOffset` ordering limits).

## Consequences
- Positive: double booking impossible even if app check is skipped; availability = "no claim in slots".
- Negative: if alignment ever changes from 15 min, migration required (new ADR). Single writer limits throughput (fine for demo).
- Follow-up: database-engineer reviews schema/indexes.

## Verification
1. Integration test (US-005-AC3): `WebApplicationFactory`, **file-based** temp SQLite, 10 users fire `POST /api/v1/bookings` in parallel via `Task.WhenAll` behind a barrier → exactly 1×201, 9×409 `booking.room-conflict`; DB holds 1 active booking and 4 claims (1 h). Repeat 20× in CI.
2. DB test: raw insert of overlapping claim throws unique violation.
3. Cancel → rebook same slot succeeds.
