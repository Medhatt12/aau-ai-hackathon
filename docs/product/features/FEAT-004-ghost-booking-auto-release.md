# FEAT-004 — Check-in, ghost-booking detection & release

| Field | Value |
|---|---|
| Epic | `EPIC-004` |
| Status | NOT_STARTED |
| Priority | Rank 4 / MUST — this is the product hypothesis (WSJF 3.6; ranked after its dependencies) |
| Owner | product-owner |
| Version | 1 (2026-11-27) |

## Business objective
Booked-but-unused rooms (ghost bookings) waste space. SpacePulse detects them using check-in and privacy-preserving presence data and releases them automatically — but **only when absence is verified**, so nobody loses a room because a sensor was offline. Early release returns rooms when meetings end early.

## Target users
Emma (gets freed rooms, keeps her own bookings safe), Felix (higher utilization) — [personas.md](../personas.md).

## Success metrics
| Metric | Baseline | Target | How measured |
|---|---|---|---|
| M-01 Room-hours recovered | UNKNOWN | ≥ 1 h in demo scenario | Booking events |
| M-05 Auto-release latency | n/a | ≤ 60 s p95 after grace expiry | Booking events |
| Rooms freed on Unknown data | n/a | 0 | Automated test US-011-AC3 |

## Scope
- **MVP (in scope):** check-in window; presence check-in (from occupancy); manual check-in; verified/unverified ghost classification; auto-release of verified ghost bookings; early release; configurable demo timers.
- **Out of scope:** EcoPoints effects (FEAT-006), notifications (US-014, COULD), automatic end of checked-in bookings when the room empties (later), location-verified check-in, FacilityManager manual release of Unconfirmed bookings (later).
- **Simulated vs physical:** demonstrated with the simulator scenario "ghost-booking" (`SIMULATED`). No E84 kits exist (DEC-013); a remote Live Lab board cannot sense the demo room, so ghost-booking AC are verified only as `SIMULATED`.

## Business rules
`BR-002` roles, `BR-011` check-in window, `BR-012` ghost booking / verified, `BR-013` auto-release, `BR-014` demo timers, `BR-015` early release, `BR-016` Unknown handling — see [business-rules.md](../business-rules.md).

Production defaults used in AC: check-in opens 10 min before start, grace 10 min.

## User stories

### US-011 — Detect verified ghost bookings and auto-release
**As** Felix **I want** booked rooms nobody uses to be released automatically **so that** others can use them.

| Field | Value |
|---|---|
| Feature | `FEAT-004` |
| Priority | MUST, Tier 1 |
| Size / estimate | M / 4 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-011-AC1` — Given Orion is booked 10:00–11:00, occupancy is known `Vacant` from 09:50 to 10:10 and there is no manual check-in, When 10:10 passes, Then within 60 s the booking becomes `Auto-Released`, is classified "Verified ghost booking", its effective end is the release time, and the board shows Orion `Free` within 2 s of release (BR-012, BR-013).
- `US-011-AC2` — Given the same booking, When the backend receives an `Occupied` state at 10:04 (backend receive time, BR-011), Then the booking becomes `CheckedIn` (presence) and is not released (BR-011).
- `US-011-AC3` — Given the same booking and Orion `Unknown` at 10:10 (or Unknown for > 20 % of 09:50–10:10), When 10:10 passes, Then the booking is **not** released, stays active, and is flagged "Unconfirmed — sensor unknown" for Emma and Felix (BR-012, BR-013, BR-016).
- `US-011-AC4` — Given Orion was auto-released at 10:10:30, When Ben searches 10:15–11:00, Then Orion is available and Ben can book it.
- `US-011-AC5` — Given the backend received `Occupied` for Orion only until 09:48 (previous meeting) and `Vacant` afterwards, When 10:10 passes, Then presence before 09:50 does not count as check-in and the booking is auto-released.
- `US-011-AC9` — Given Orion was known `Vacant` throughout 09:50–10:10 but one message in the window was flagged clock skew (> 5 s) or late/out of order, or the device rebooted (new boot ID) at 10:02, When 10:10 passes, Then the booking is classified Unverified, is not released, and is flagged "Unconfirmed — sensor unknown" (BR-012).
- `US-011-AC6` — Given a booking for the 10:00 slot created at 10:05, When evaluated, Then its check-in window runs 10:05–10:15 and it is not released before 10:15 (BR-011).
- `US-011-AC7` — Given the environment sets grace = 1 min (demo), When a booking's details are shown, Then the effective grace "1 min (demo setting)" is displayed (BR-014).
- `US-011-AC8` — Given the backend is stopped at 10:09:50 and is up again at 10:10:20, When 10:10 has passed, Then the booking is released exactly once, within 60 s of startup.

**Evidence class:** `SIMULATED` (scenario "ghost-booking").

### US-012 — Manual check-in
**As** Emma **I want** to check in to my booking **so that** it is kept even if no sensor confirms my presence.

| Field | Value |
|---|---|
| Feature | `FEAT-004` |
| Priority | MUST, Tier 1 (committed scope) |
| Size / estimate | S / 3 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-012-AC1` — Given Emma's booking 10:00–11:00, When she checks in at 09:55, Then the booking becomes `CheckedIn` (manual) and is never auto-released.
- `US-012-AC2` — Given the same booking, When she tries at 09:45, Then it is rejected with "Check-in opens at 09:50"; When she tries at 10:11 after auto-release, Then it is rejected with "Booking was released".
- `US-012-AC3` — Given Emma's booking, When Ben tries to check it in, Then 403 and the status is unchanged (BR-002).
- `US-012-AC4` — Given Orion is `Unknown`, When Emma checks in manually at 10:05, Then the booking is `CheckedIn` and no "Unconfirmed" flag is set.
- `US-012-AC5` — Given Emma checks in twice, Then the second request succeeds idempotently and no duplicate check-in is recorded.

**Evidence class:** N/A.

### US-013 — Early release
**As** Emma **I want** to release my room when my meeting ends early **so that** colleagues can use it.

| Field | Value |
|---|---|
| Feature | `FEAT-004` |
| Priority | MUST, Tier 1 (committed scope; first cut if over budget) |
| Size / estimate | S / 2 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-013-AC1` — Given Emma's `CheckedIn` booking 10:00–11:00, When she releases at 10:32, Then the status is `Released-Early`, the effective end is 10:32, the board shows Orion `Free` within 2 s, and Orion is bookable from the current slot (BR-015).
- `US-013-AC2` — Given the same release at 10:32 after check-in at 10:00, Then the booking is recorded as reward-eligible (≥ 15 min remaining, checked in ≥ 10 min); a release at 10:50 is recorded as not eligible.
- `US-013-AC3` — Given Emma's booking, When Ben tries to release it, Then 403; When Felix releases it, Then it is released (BR-002).
- `US-013-AC4` — Given a `Confirmed` (not checked-in) or already ended booking, When release is requested, Then it is rejected (cancel applies before start, BR-010).

**Evidence class:** N/A.

### US-014 — In-app notification on auto-release (COULD)
Concise story and AC in [backlog.md](../backlog.md#concise-stories-not-yet-in-a-feature-spec).

## Dependencies
- FEAT-002 (bookings), FEAT-003 (occupancy state, live board).
- Architect: scheduling of grace expiry, idempotency approach (INIT-T02).
- UX: check-in / release actions, "Unconfirmed" flag display (INIT-T03).

## Risks and assumptions
- Presence cannot identify who is present (limitation in [mvp-scope.md](../mvp-scope.md)).
- Manual check-in is not location-verified; a user could check in remotely (accepted MVP limitation).
- DEC-006 (no release on Unknown) and DEC-008 (demo timers) accepted 2026-11-27.

## Definition of Ready check
- [x] Objective and value clear
- [x] Measurable AC for every story
- [x] Scope and out-of-scope defined
- [x] Dependencies identified
- [ ] UX input available — pending INIT-T03
- [ ] Architecture input available — pending INIT-T02
- [x] Environment/hardware limitations documented (simulated only; no E84 kits, DEC-013)
- [x] Sliceable into increments (US-011 → US-012 → US-013)

**Verdict:** product-ready; READY once UX and architecture inputs exist.
