# FEAT-003 — Live occupancy & room status board

| Field | Value |
|---|---|
| Epic | `EPIC-003` |
| Status | NOT_STARTED |
| Priority | Rank 3 / MUST — makes real usage visible; retires the device-data risk early (WSJF 4.2) |
| Owner | product-owner |
| Version | 1 (2026-11-27) |

## Business objective
Bookings alone do not show whether rooms are used. Felix and Emma need honest, room-level occupancy — including an explicit **Unknown** — delivered live and without surveillance. The simulator makes this demonstrable regardless of hardware availability.

## Target users
Emma (find really free rooms), Felix (oversight) — [personas.md](../personas.md).

## Success metrics
| Metric | Baseline | Target | How measured |
|---|---|---|---|
| M-06 Live update latency | n/a | ≤ 2 s p95 | Instrumented test, ≥ 20 changes |
| M-08 Unknown-state share | n/a | < 5 % with all devices online | Occupancy history |
| D-04 Labelling honesty | n/a | 100 % of sensor values badged | UI checklist |

## Scope
- **MVP (in scope):** device simulator with scripted scenarios; derived occupancy state per room (`Occupied` / `Vacant` / `Unknown`); validation of device messages; live board with booking status, occupancy and evidence badge.
- **Out of scope:** people counting accuracy, heat maps, historical analytics (FEAT-008), device provisioning UI, device health view (US-010, COULD).
- **Simulated vs physical:** everything here is `SIMULATED`; the team has no E84 kits (DEC-013). A remote Infineon Live Lab board may feed a separate room "Live Lab (remote)" via FEAT-005 (US-015, stretch) using the same contract; that room's badge then shows `HW-REMOTE`.

## Business rules
`BR-009` visibility, `BR-016` Unknown handling (stale > 30 s), `BR-017` derived data only / validation / 7-day retention, `BR-018` evidence labelling, `BR-030` privacy baseline — see [business-rules.md](../business-rules.md).

## User stories

### US-007 — Device simulator with scripted scenarios (technical enabler, demo-visible)
**As** Felix as demo operator **I want** simulated room devices that can play scripted scenarios **so that** the full flow is demonstrable and testable without hardware.

| Field | Value |
|---|---|
| Feature | `FEAT-003` |
| Priority | MUST, Tier 0 |
| Size / estimate | S / 3 h |
| Type | technical enabler (executable verification required) |
| Status | READY — AC1–AC2 (ITER-00, 2026-11-27); AC3–AC4 NOT_STARTED (ITER-02) |

- `US-007-AC1` — Given the simulator is configured for ≥ 6 rooms, When it starts, Then each simulated device publishes a heartbeat at least every 10 s and its occupancy state on every change and at least every 10 s.
- `US-007-AC2` — Given every simulator message, When validated against the telemetry contract, Then it passes and contains only derived fields (no audio, video or image data) and source `SIMULATED` (BR-017, BR-018, BR-030).
- `US-007-AC3` — Given scenario file "ghost-booking" defining timed occupancy changes per room, When it is run, Then each event is published within ±1 s of its scripted offset, and repeated runs publish the same events in the same order.
- `US-007-AC4` — Given scenario step "device-offline" for Orion, When it executes, Then Orion's device stops publishing until a "device-online" step.

**Evidence class:** `SIMULATED`.

### US-008 — Room occupancy state with explicit Unknown
**As** Felix **I want** each room's occupancy derived from device data with an explicit Unknown **so that** no decision is ever based on missing data.

| Field | Value |
|---|---|
| Feature | `FEAT-003` |
| Priority | MUST, Tier 1 |
| Size / estimate | M / 4 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-008-AC1` — Given Orion's device reports `Occupied`, When the message is received, Then Orion's state is `Occupied` within 1 s.
- `US-008-AC2` — Given Orion's last valid occupancy message is 31 s old, When the state is read, Then it is `Unknown` — never `Vacant` or free (BR-016).
- `US-008-AC3` — Given Orion is `Unknown`, When a valid `Vacant` message arrives, Then the state is `Vacant` within 1 s.
- `US-008-AC4` — Given a message that violates the contract schema, comes from an unregistered device, or names a room the device is not assigned to, When received, Then it is discarded, a log entry without personal data is written, and the room state is unchanged (BR-017).
- `US-008-AC5` — Given a message whose timestamp is older than the last accepted message for that device, When received, Then it is ignored.
- `US-008-AC6` — Given room "Atlas" has no assigned device, Then its state is permanently `Unknown` with reason "No sensor".
- `US-008-AC7` — Given occupancy events older than 7 days, When the daily retention run completes, Then they are no longer retrievable (BR-017).

**Evidence class:** `SIMULATED` (same AC may be re-run for the "Live Lab (remote)" room as `HW-REMOTE` via US-015).

### US-009 — Live room status board
**As** Emma **I want** a live board of all rooms with booking status and current occupancy **so that** I see real usage at a glance.

| Field | Value |
|---|---|
| Feature | `FEAT-003` |
| Priority | MUST, Tier 1 |
| Size / estimate | M / 4 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-009-AC1` — Given 6 seeded rooms, When Emma opens the board, Then each room shows name, capacity, booking status now (`Free` / `Booked` / `Checked-in`), occupancy (`Occupied` / `Vacant` / `Unknown`), evidence badge (`SIMULATED` / `HW-REMOTE`) and last-updated time.
- `US-009-AC2` — Given the board is open, When a room's occupancy changes, Then the board shows the new state without reload within 2 s at p95 of backend receipt (simulated environment, 6 rooms, ≥ 20 changes) (M-06).
- `US-009-AC3` — Given a room is `Unknown`, Then it is shown with the text "Unknown" and a style distinct from `Vacant` (not color-only).
- `US-009-AC4` — Given a booking is auto-released or cancelled, Then the room's booking status on the board changes to `Free` within 2 s.
- `US-009-AC5` — Given the live connection drops, When 10 s pass, Then a banner "Live updates paused" is shown and values are marked stale; When the connection returns, Then the board refreshes to current values automatically.
- `US-009-AC6` — Given all rooms are fed by the simulator, Then 100 % show the `SIMULATED` badge and none is labelled hardware (BR-018).
- `US-009-AC7` — Given Ben's booking in Orion, When Emma views the board, Then she sees "Booked" without Ben's name or title (BR-009).

**Evidence class:** `SIMULATED`.

### US-010 — Device health and last-seen view (COULD)
Concise story and AC in [backlog.md](../backlog.md#concise-stories-not-yet-in-a-feature-spec).

## Dependencies
- FEAT-001 (stack, sign-in).
- `mqtt:telemetry` contract (iot-engineer, INIT-T06) and real-time push contract (architect, INIT-T02).
- UX: board layout, Unknown/stale/badge styling (INIT-T03).

## Risks and assumptions
- Stale threshold 30 s assumes ≤ 10 s publish interval; the iot-engineer may propose different values → product-owner confirms.
- `ASSUMPTION:` occupancy is binary (`Occupied`/`Vacant`); people count is **not** part of the MVP (BR-017 v2). Publish interval 10 s and staleness 30 s are confirmed.

## Definition of Ready check
- [x] Objective and value clear
- [x] Measurable AC for every story
- [x] Scope and out-of-scope defined
- [x] Dependencies identified
- [ ] UX input available — pending INIT-T03
- [ ] Architecture input available — pending INIT-T02 / INIT-T06 contracts
- [x] Environment/hardware limitations documented (simulator only; no E84 kits, DEC-013; optional `HW-REMOTE` via FEAT-005)
- [x] Sliceable into increments (US-007 → US-008 → US-009)

**Verdict:** product-ready; READY once contracts and UX spec exist.
