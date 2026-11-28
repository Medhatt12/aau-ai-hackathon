# FEAT-002 — Room booking

| Field | Value |
|---|---|
| Epic | `EPIC-002` |
| Status | NOT_STARTED |
| Priority | Rank 2 / MUST — core user value and prerequisite for ghost-booking detection (WSJF 3.8) |
| Owner | product-owner |
| Version | 1 (2026-11-27) |

## Business objective
Emma needs to reserve a suitable room without double bookings. Bookings are the reference against which occupancy is compared; without reliable bookings there are no ghost bookings to detect.

## Target users
Emma (primary), Felix (oversight) — [personas.md](../personas.md).

## Success metrics
| Metric | Baseline | Target | How measured |
|---|---|---|---|
| Double bookings | n/a | 0 under concurrent load (10 parallel requests) | Automated concurrency test |
| Time to book (UI) | n/a | ≤ 3 interactions after search | Demo walk-through |

## Scope
- **MVP (in scope):** search availability by date/time/attendees; create booking; conflict prevention; list and cancel own bookings; booking visibility rules.
- **Out of scope:** recurring bookings, invitations/attendee lists, calendar sync, room administration (FEAT-013), editing a booking (cancel + rebook instead).
- **Simulated vs physical:** no hardware.

## Business rules
`BR-003` time alignment/timezone, `BR-004` duration, `BR-005` booking horizon, `BR-006` conflict, `BR-007` per-user limits, `BR-008` attendees vs capacity, `BR-009` visibility, `BR-010` cancellation — see [business-rules.md](../business-rules.md).

Seed data used in AC: rooms **Orion** (capacity 6), **Vega** (4), **Lyra** (12), plus ≥ 3 more. "D" is a working day within the next 14 days.

## User stories

### US-003 — Find available rooms for a time slot
**As** Emma **I want** to see which rooms are free for a date, time slot and group size **so that** I can choose a room quickly.

| Field | Value |
|---|---|
| Feature | `FEAT-002` |
| Priority | MUST, Tier 1 |
| Size / estimate | S / 3 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-003-AC1` — Given Orion is booked D 10:00–11:00 and Vega and Lyra have no bookings on D, When Emma searches D 10:30–11:30 for 4 attendees, Then Vega and Lyra are listed as available and Orion is not.
- `US-003-AC2` — Given the same data, When Emma searches for 8 attendees, Then only rooms with capacity ≥ 8 (Lyra) are listed (BR-008).
- `US-003-AC3` — Given a search with end ≤ start, or a slot violating BR-004/BR-005, When submitted, Then a validation message names the violated limit and no results are shown.
- `US-003-AC4` — Given Orion's 10:00–11:00 booking was cancelled or released at 10:12, When Emma searches D 10:15–11:00, Then Orion is listed as available (BR-006).
- `US-003-AC5` — Given 50 seeded rooms, When a search is executed, Then results are returned within 1 s at p95 (≥ 20 requests, local demo environment).
- `US-003-AC6` — Given Ben's booking in Orion, When Emma views Orion's schedule, Then she sees "Booked 10:00–11:00" without Ben's name or title (BR-009).

### US-004 — Book a room
**As** Emma **I want** to book an available room **so that** the room is guaranteed for my meeting.

| Field | Value |
|---|---|
| Feature | `FEAT-002` |
| Priority | MUST, Tier 1 |
| Size / estimate | M / 4 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-004-AC1` — Given Vega is free D 14:00–15:00, When Emma books it for 3 attendees with title "Sprint review", Then the booking is persisted with status `Confirmed`, shown in her bookings, and Vega is no longer available D 14:00–15:00 for other users.
- `US-004-AC2` — Given a requested duration of 10 min or 4 h 15 min, When Emma submits, Then the booking is rejected with "Duration must be between 15 minutes and 4 hours" (BR-004).
- `US-004-AC3` — Given now is 13:20, When Emma books 13:00–14:00, Then it is rejected (start before the current slot 13:15); When she books 13:15–14:00, Then it is accepted (BR-005).
- `US-004-AC4` — Given today is day T, When Emma books on T + 15 days, Then it is rejected with "Bookings are possible up to 14 days ahead" (BR-005).
- `US-004-AC5` — Given Emma has a `Confirmed` booking D 14:00–15:00 in Vega, When she books Lyra D 14:30–15:30, Then it is rejected with "You already have a booking at this time"; and Given she already has 5 active future bookings, When she books a 6th, Then it is rejected (BR-007).
- `US-004-AC6` — Given a start of 14:10, When submitted through the API, Then it is rejected for misalignment (BR-003); the UI only offers 15-minute steps.
- `US-004-AC7` — Given 7 attendees for Orion (capacity 6), When submitted, Then it is rejected with "Room capacity is 6" (BR-008).
- `US-004-AC8` — Given a confirmed booking, When the backend restarts, Then the booking is still present and blocking.
- `US-004-AC9` — Given bookable hours 07:00–22:00, When Emma books 21:30–22:30 or 06:45–07:30, Then it is rejected with "Bookable hours are 07:00–22:00"; 21:00–22:00 is accepted (BR-005).

### US-005 — Prevent conflicting bookings
**As** Emma **I want** the system to prevent double bookings **so that** a confirmed room is really mine.

| Field | Value |
|---|---|
| Feature | `FEAT-002` |
| Priority | MUST, Tier 1 |
| Size / estimate | S / 2 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-005-AC1` — Given Orion is booked D 10:00–11:00 by Emma, When Ben requests Orion D 10:30–11:30, Then the request is rejected with "Room already booked" and no booking for Ben is persisted (BR-006).
- `US-005-AC2` — Given the same booking, When Ben requests Orion D 11:00–12:00, Then it is accepted (half-open intervals).
- `US-005-AC3` — Given Orion is free D 15:00–16:00, When 10 requests from 10 different users for that slot arrive concurrently, Then exactly 1 is confirmed and 9 are rejected as conflicts (automated concurrency test).
- `US-005-AC4` — Given a conflicting request sent directly to the API (bypassing the UI), Then it is rejected identically to AC1.

### US-006 — View and cancel my bookings
**As** Emma **I want** to see my bookings and cancel ones I no longer need **so that** I free rooms for others.

| Field | Value |
|---|---|
| Feature | `FEAT-002` |
| Priority | MUST, Tier 1 (committed scope) |
| Size / estimate | S / 3 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-006-AC1` — Given Emma has bookings from the last 7 days and upcoming ones, When she opens "My bookings", Then they are listed by start time with status (`Confirmed`, `CheckedIn`, `Cancelled`, `Released-Early`, `Auto-Released`, `Completed`, or flag "Unconfirmed — sensor unknown").
- `US-006-AC2` — Given a `Confirmed` booking starting in 2 h, When Emma cancels it, Then status becomes `Cancelled`, the slot is bookable by others within 2 s, and no EcoPoints entry is created (BR-010).
- `US-006-AC3` — Given Emma's booking, When Ben tries to cancel it, Then 403; When Felix cancels it with reason "Room maintenance", Then it is cancelled and the reason is recorded (BR-002).
- `US-006-AC4` — Given a booking that has already started, When Emma tries to cancel, Then cancel is not offered and the API rejects it; early release (US-013) is offered instead if checked in.
- `US-006-AC5` — Given a booking that ended 91 days ago, When the daily retention run completes, Then it is no longer retrievable by any user or API; a booking that ended 89 days ago still is (BR-032).

## Dependencies
- FEAT-001 (sign-in, seed data).
- REST contract for rooms/bookings (architect, INIT-T02).
- UX: search, booking form, My bookings (ux-designer, INIT-T03).

## Risks and assumptions
- Concurrency guarantee on SQLite must be confirmed by the architect (US-005-AC3).
- `ASSUMPTION:` timezone Europe/Vienna; DST edge cases are covered by storing UTC.

## Definition of Ready check
- [x] Objective and value clear
- [x] Measurable AC for every story
- [x] Scope and out-of-scope defined
- [x] Dependencies identified
- [ ] UX input available — pending INIT-T03
- [ ] Architecture input available — pending INIT-T02 (REST contract, concurrency approach)
- [x] Environment/hardware limitations documented (no hardware)
- [x] Sliceable into increments (US-003 → US-004 → US-005 → US-006)

**Verdict:** product-ready; READY once UX and REST contract exist.
