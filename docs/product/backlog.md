# SpacePulse — Product Backlog

| Field | Value |
|---|---|
| Owner | product-owner (only writer) |
| Status | DRAFT — awaiting human approval (INIT-T01) |
| Version | 1 (2026-11-27) |
| Assumed capacity | **80 developer-hours** band (proposed DEC-005); cut lines for 40 / 80 / 140 h below |

Related: [vision.md](vision.md) · [business-rules.md](business-rules.md) · [mvp-scope.md](mvp-scope.md) · [roadmap.md](roadmap.md) · [success-metrics.md](success-metrics.md)

## Estimation and scoring conventions
- **Estimate (h)** = developer-hours per story **including** implementation, automated tests, review fixes and integration. A **25 % buffer** is added on top, per cut line (not inside story estimates).
- A cut line fits a band when `Σ estimates × 1.25 ≤ band (±5 %)`.
- **Evidence class** (hardware-related stories): `HW-PHYSICAL` target with `SIMULATED` fallback, or `SIMULATED` only; `N/A` = no hardware involvement. Hardware capabilities are **UNVERIFIED** until the embedded-engineer reports otherwise (INIT-T04).
- **WSJF-lite** = (Business value + Time criticality + Risk reduction) ÷ Effort, scale 1/2/3/5/8. Effort points from feature hours: ≤ 3 h = 1, 4–6 h = 2, 7–10 h = 3, 11–16 h = 5, > 16 h = 8.
- **Ordering:** MoSCoW, then WSJF-lite (of the parent feature), then tie-breakers: unblocks more items → retires higher risk → verifiable with available evidence (SIMULATED before awaiting hardware) → lower effort → lower ID.
- **Tier:** T0 walking skeleton (never cut), T1 core value, T2 differentiators, T3 polish.
- All statuses are `NOT_STARTED`.

## Epics
| ID | Epic (outcome) | Problem | Features |
|---|---|---|---|
| EPIC-001 | Platform foundation & demo access — the stack runs with one command and users sign in | enabler | FEAT-001 |
| EPIC-002 | Room booking — users reserve rooms without conflicts | PS-1 | FEAT-002, FEAT-013 |
| EPIC-003 | Real-time occupancy sensing — rooms report honest, privacy-preserving occupancy | PS-1, PS-2 | FEAT-003, FEAT-005 |
| EPIC-004 | Ghost-booking prevention — unused bookings are released automatically | PS-1, PS-2 | FEAT-004 |
| EPIC-005 | Responsible usage — reliable behavior is rewarded fairly | PS-1 | FEAT-006 |
| EPIC-006 | Energy & sustainability — empty rooms go to Eco, savings are estimated transparently | PS-3 | FEAT-007, FEAT-008 |
| EPIC-007 | Smart workspace discovery — users find the right / quiet room | PS-1 | FEAT-009, FEAT-010 |
| EPIC-008 | AI Lost & Found — forgotten items are flagged privately | — (delight) | FEAT-011 |
| EPIC-009 | Demo readiness — the demo is reproducible and honest | enabler | FEAT-012 |

## Features (ordered)
| Rank | ID | Feature | Epic | MoSCoW | BV | TC | RR | Effort (h → pts) | WSJF | Spec | Depends on |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | FEAT-001 | Executable foundation & demo access | EPIC-001 | MUST | 3 | 8 | 8 | 9 → 3 | 6.3 | [spec](features/FEAT-001-foundation-demo-access.md) | — |
| 2 | FEAT-002 | Room booking | EPIC-002 | MUST | 8 | 8 | 3 | 12 → 5 | 3.8 | [spec](features/FEAT-002-room-booking.md) | FEAT-001 |
| 3 | FEAT-003 | Live occupancy & room status board | EPIC-003 | MUST | 8 | 5 | 8 | 13 → 5 | 4.2 | [spec](features/FEAT-003-live-occupancy.md) | FEAT-001; MQTT telemetry contract (INIT-T06) |
| 4 | FEAT-004 | Check-in, ghost-booking detection & release | EPIC-004 | MUST | 8 | 5 | 5 | 11 → 5 | 3.6 | [spec](features/FEAT-004-ghost-booking-auto-release.md) | FEAT-002, FEAT-003 |
| 5 | FEAT-005 | Physical presence sensing on PSoC Edge E84 | EPIC-003 | SHOULD (conditional on hardware) | 8 | 3 | 8 | 10 → 3 | 6.3 | backlog only (refine before use) | FEAT-003; INIT-T04 capability spike; DEC-002 |
| 6 | FEAT-007 | Eco/Comfort room mode | EPIC-006 | SHOULD (US-020) | 5 | 2 | 3 | 11 → 5 | 2.0 | backlog only | FEAT-003, FEAT-002 |
| 7 | FEAT-006 | EcoPoints & booking reliability | EPIC-005 | SHOULD (US-016/017/019) | 5 | 2 | 2 | 11 → 5 | 1.8 | backlog only | FEAT-004 |
| 8 | FEAT-012 | Demo control (one-click scenario & reset) | EPIC-009 | COULD | 2 | 2 | 1 | 3 → 1 | 5.0 | backlog only | FEAT-003 |
| 9 | FEAT-008 | Sustainability dashboard | EPIC-006 | COULD (first swap-in) | 5 | 2 | 1 | 4 → 2 | 4.0 | backlog only | FEAT-007 |
| 10 | FEAT-009 | Smart Room Match | EPIC-007 | COULD | 5 | 1 | 1 | 6 → 2 | 3.5 | backlog only | FEAT-002 (FEAT-010 optional) |
| 11 | FEAT-010 | Live Quiet Zones | EPIC-007 | COULD | 3 | 1 | 2 | 10 → 3 | 2.0 | backlog only | FEAT-003 |
| 12 | FEAT-011 | AI Lost & Found | EPIC-008 | COULD (simulated) / WONT (on-device model) | 3 | 1 | 2 | 20 → 8 | 0.8 | backlog only | FEAT-003; INIT-T05 |
| 13 | FEAT-013 | Room administration | EPIC-002 | WONT (this release) | 2 | 1 | 1 | 4 → 2 | 2.0 | — | FEAT-001 |

Note: FEAT-001 and FEAT-005 tie at 6.3; FEAT-001 is ranked first (MUST, unblocks everything). FEAT-012 and FEAT-008 score high on WSJF but are COULD: they are the **first items to pull in** when slack appears.

## Stories (ordered)
| Rank | ID | Story | Feature | MoSCoW | Tier | Est. h | Depends on | Evidence class | Status |
|---|---|---|---|---|---|---|---|---|---|
| 1 | US-001 | Executable walking skeleton (technical enabler) | FEAT-001 | MUST | T0 | 7 | — | SIMULATED (heartbeat) | NOT_STARTED |
| 2 | US-002 | Demo sign-in with seeded users and roles | FEAT-001 | MUST | T0 | 2 | US-001 | N/A | NOT_STARTED |
| 3 | US-007 | Device simulator with scripted scenarios (technical enabler, demo-visible) | FEAT-003 | MUST | T0 | 3 | US-001; `mqtt:telemetry` contract | SIMULATED | NOT_STARTED |
| 4 | US-003 | Find available rooms for a time slot | FEAT-002 | MUST | T1 | 3 | US-002 | N/A | NOT_STARTED |
| 5 | US-004 | Book a room | FEAT-002 | MUST | T1 | 4 | US-003 | N/A | NOT_STARTED |
| 6 | US-005 | Prevent conflicting bookings (incl. concurrent) | FEAT-002 | MUST | T1 | 2 | US-004 | N/A | NOT_STARTED |
| 7 | US-008 | Room occupancy state with explicit Unknown | FEAT-003 | MUST | T1 | 4 | US-007 | SIMULATED (HW-PHYSICAL via US-015) | NOT_STARTED |
| 8 | US-009 | Live room status board | FEAT-003 | MUST | T1 | 4 | US-008, US-003 | SIMULATED (HW-PHYSICAL via US-015) | NOT_STARTED |
| 9 | US-011 | Detect verified ghost bookings and auto-release | FEAT-004 | MUST | T1 | 4 | US-004, US-008 | SIMULATED (HW-PHYSICAL via US-015) | NOT_STARTED |
| 10 | US-012 | Manual check-in | FEAT-004 | MUST | T1 | 3 | US-004 | N/A | NOT_STARTED |
| 11 | US-006 | View and cancel my bookings | FEAT-002 | MUST | T1 | 3 | US-004 | N/A | NOT_STARTED |
| 12 | US-013 | Early release | FEAT-004 | MUST | T1 | 2 | US-006, US-011 | N/A | NOT_STARTED |
| 13 | US-015 | E84 radar presence published as derived occupancy | FEAT-005 | SHOULD | T2 | 10 | US-008; INIT-T04; DEC-002 | HW-PHYSICAL target; fallback SIMULATED (US-007) | NOT_STARTED |
| 14 | US-020 | Automatic Eco/Comfort mode on a simulated indicator | FEAT-007 | SHOULD | T2 | 4 | US-008, US-004 | SIMULATED (indicator) | NOT_STARTED |
| 15 | US-016 | Earn EcoPoints and see my balance | FEAT-006 | SHOULD | T2 | 3 | US-011, US-013 | N/A | NOT_STARTED |
| 16 | US-017 | Penalty for verified ghost bookings | FEAT-006 | SHOULD | T2 | 3 | US-016; **ships only with US-019** | N/A (relies on US-011 evidence) | NOT_STARTED |
| 17 | US-019 | Appeal a penalty | FEAT-006 | SHOULD | T2 | 3 | US-017 | N/A | NOT_STARTED |
| 18 | US-030 | One-click demo scenario and demo reset | FEAT-012 | COULD | T3 | 3 | US-007, US-002 | SIMULATED | NOT_STARTED |
| 19 | US-010 | Device health and last-seen view | FEAT-003 | COULD | T3 | 2 | US-008 | SIMULATED / HW-PHYSICAL | NOT_STARTED |
| 20 | US-023 | Sustainability KPI dashboard (estimates) | FEAT-008 | COULD | T2 | 4 | US-020, US-011 | SIMULATED | NOT_STARTED |
| 21 | US-014 | In-app notification on auto-release | FEAT-004 | COULD | T3 | 2 | US-011 | N/A | NOT_STARTED |
| 22 | US-024 | Smart Room Match with explanation and direct booking | FEAT-009 | COULD | T2 | 6 | US-003, US-004 (US-025 optional) | N/A | NOT_STARTED |
| 23 | US-025 | Live Quiet Zones (simulated noise level) | FEAT-010 | COULD | T2 | 4 | US-007 | SIMULATED | NOT_STARTED |
| 24 | US-021 | Mode command acknowledgement and timeout | FEAT-007 | COULD | T3 | 3 | US-020 | SIMULATED | NOT_STARTED |
| 25 | US-022 | Eco/Comfort shown on E84 low-voltage LED/display | FEAT-007 | COULD | T2 | 4 | US-020; INIT-T04 | HW-PHYSICAL target; fallback SIMULATED indicator | NOT_STARTED |
| 26 | US-026 | E84 microphone noise level (on-device, derived) | FEAT-010 | COULD | T2 | 6 | US-025; INIT-T04 | HW-PHYSICAL target; fallback SIMULATED | NOT_STARTED |
| 27 | US-018 | EcoPoints history and reliability score | FEAT-006 | COULD | T3 | 2 | US-016 | N/A | NOT_STARTED |
| 28 | US-027 | Potential forgotten-item alert to last booker (simulated detection) | FEAT-011 | COULD | T3 | 5 | US-007, US-004 | SIMULATED | NOT_STARTED |
| 29 | US-028 | Lost & Found resolution workflow | FEAT-011 | COULD | T3 | 3 | US-027 | N/A | NOT_STARTED |
| — | US-029 | On-device forgotten-item detection model on E84 | FEAT-011 | WONT (this release) | — | 12 | US-027; INIT-T05 model feasibility | HW-PHYSICAL | NOT_STARTED |
| — | US-031 | Room administration (create/edit/deactivate rooms) | FEAT-013 | WONT (this release) | — | 4 | US-002 | N/A | NOT_STARTED |

Total backlog: **124 h** (excl. buffer).

## Cut lines (capacity bands)
| Band | Stories included (cumulative) | Σ est. | + 25 % buffer | Demo sentence |
|---|---|---|---|---|
| **~40 h** (minimum viable demo) | US-001, US-002, US-007, US-003, US-004, US-005, US-008, US-009, US-011 | **33 h** | 8 h → **41 h** | "I book a room; nobody shows up (simulated sensor); the room is released automatically and shown free live; a conflicting booking is rejected." |
| **~80 h** (recommended) | 40 h band + US-012, US-006, US-013, US-015, US-020, US-016, US-017, US-019 | **64 h** | 16 h → **80 h** | "…plus manual check-in, early release with EcoPoints, fair appealable penalties, Eco mode for empty rooms, and one room driven by a real E84 radar." |
| **~140 h** (full showcase) | 80 h band + US-030, US-010, US-023, US-014, US-024, US-025, US-021, US-022, US-026, US-018, US-027, US-028 | **108 h** | 27 h → **135 h** | "…plus sustainability dashboard, Smart Room Match, Quiet Zones, Lost & Found alerts and a one-click demo." |

**Conditional swaps**
- **Hardware unavailable or capability spike fails** (decision point: end of ITER-01, see [mvp-scope.md](mvp-scope.md)): in the 80 h band replace US-015 (10 h) with US-023 (4 h) + US-010 (2 h) + US-014 (2 h) + US-018 (2 h) = 10 h. In the 140 h band, US-022 and US-026 are dropped; the 10 h become buffer. Demo is then fully `SIMULATED` and labelled as such (DEC-002).
- **Appeal (US-019) at risk:** US-017 is cut together with it (BR-020). Rewards (US-016) stay.
- **Behind schedule at the 40 h checkpoint:** stop adding T2; finish T1 first.

## Concise stories (not yet in a feature spec)
These need refinement into a feature spec (DoR) before their iteration starts. Evidence class must be stated in every test.

**US-010 — Device health and last-seen view** (FEAT-003). As Felix, I want to see each device's status, so offline sensors are fixed before they cause Unknown rooms.
- US-010-AC1 — Given device D1 last reported 45 s ago (stale threshold 30 s, BR-016), When Felix opens Device health, Then D1 shows "Offline", last-seen time and its evidence class.
- US-010-AC2 — Given an Employee, When opening Device health, Then access is denied (403) (BR-002).

**US-014 — In-app notification on auto-release** (FEAT-004). As Emma, I want to be told when my booking was released, so I am not surprised at the door.
- US-014-AC1 — Given Emma's booking is auto-released, When she has the app open, Then an in-app notification "Your booking for Orion 10:00–11:00 was released (no check-in)" appears within 5 s; otherwise it is shown at next sign-in (BR-031).
- US-014-AC2 — Given Ben, Then he receives no notification about Emma's booking.
- US-014-AC3 — Given Emma's booking 10:00–11:00 is not checked in and grace is 10 min, When 10:05 passes (5 min before grace expiry; with a demo grace < 5 min: at booking start), Then an in-app warning "Orion: check in by 10:10 or the room will be released" with a Check-in action appears within 5 s (UXQ-01).

**US-015 — E84 radar presence as derived occupancy** (FEAT-005). As Felix, I want a real room sensor to drive occupancy, so the system is proven on real hardware without cameras.
- US-015-AC1 — Given an E84 kit assigned to room "Orion" with verified radar presence capability, When a person enters and stays ≥ 10 s, Then Orion shows `Occupied` with badge `HW-PHYSICAL` within 3 s p95 (M-07, ≥ 20 trials, evidence class `HW-PHYSICAL`).
- US-015-AC2 — Given the person leaves, When no presence for the device's vacancy timeout (value from capability spike, ≤ 60 s), Then Orion shows `Vacant`.
- US-015-AC3 — Given the kit is unplugged, Then Orion shows `Unknown` within 35 s (BR-016) and never `Vacant`.
- US-015-AC4 — Given broker traffic is captured for 5 min, Then device payloads contain only contract fields (no raw radar frames, audio or images) (BR-030, BR-017).
- Fallback: if capability is `NOT_SUPPORTED`/unavailable, the room stays on the simulator, labelled `SIMULATED`.

**US-016 — Earn EcoPoints and see my balance** (FEAT-006). As Emma, I want points for reliable behavior, so responsible use feels rewarding.
- US-016-AC1 — Given Emma checks in at 09:58 for a 10:00 booking, Then +5 is recorded once with rule BR-019 and her balance updates within 2 s.
- US-016-AC2 — Given a CheckedIn booking 10:00–11:00 checked in at 10:00, When Emma releases at 10:30, Then +10 is recorded (BR-015); releasing at 10:50 (10 min left) records 0.
- US-016-AC3 — Given Emma already earned 30 points today, Then further rewards today record 0 with reason "Daily cap reached".
- US-016-AC4 — Given Ben, When requesting Emma's balance, Then 403 (BR-022).

**US-017 — Penalty for verified ghost bookings** (FEAT-006). As Felix, I want verified no-shows to cost points, so people cancel bookings they do not need.
- US-017-AC1 — Given a Verified ghost booking (BR-012) auto-released, Then −15 is recorded linked to the booking, and the balance never drops below 0 (BR-020).
- US-017-AC2 — Given an Unverified ghost booking or a cancellation, Then no penalty is recorded.
- US-017-AC3 — Given Emma already has a penalty today, Then a second verified ghost booking today records 0 with reason "Daily penalty limit".
- US-017-AC4 — Given the penalty, Then Emma sees it with an "Appeal" action and the occupancy evidence summary (known % of window, Vacant at expiry).
- US-017-AC5 — Given a penalty is recorded, Then an evidence snapshot (window, known-data %, state at expiry, device/boot IDs, quality flags, evidence class, rule version) is stored with it, and any attempt to modify the snapshot is rejected (BR-020).
- US-017-AC6 — Given the penalty feature flag is off (default), When a Verified ghost booking is auto-released, Then no penalty is recorded; the flag can be enabled only by configuration after US-019 is `VERIFIED` (BR-020).
- US-017-AC7 — Given Emma checked in manually at 10:05 while the sensor reported `Vacant`, Then no ghost booking and no penalty arise (BR-011 manual override).

**US-019 — Appeal a penalty** (FEAT-006). As Emma, I want to contest a penalty, so sensor errors do not punish me.
- US-019-AC1 — Given a penalty 3 days old, When Emma appeals with a reason ≤ 500 chars, Then the appeal is `Pending` and visible to FacilityManagers; on day 8 appeal is rejected with "Appeal period (7 days) expired" (BR-021).
- US-019-AC2 — Given Felix upholds the appeal, Then a +15 compensating entry is added, the original entry remains, and the ghost booking is marked "Overturned".
- US-019-AC3 — Given Felix marks the room device faulty for the window, Then all penalties for that room and window are reversed automatically.
- US-019-AC4 — Given an Employee, When deciding an appeal, Then 403.

**US-018 — EcoPoints history and reliability score** (FEAT-006). As Emma, I want to see why my points changed and my reliability, so the system feels fair.
- US-018-AC1 — Given 12 ledger entries, Then history shows date, points, rule ID and booking, newest first.
- US-018-AC2 — Given 20 ended bookings of which 17 were checked in or cancelled ≥ 15 min before start, Then reliability shows 85 %; with 4 bookings it shows "Not enough data" (BR-023).

**US-020 — Automatic Eco/Comfort mode on a simulated indicator** (FEAT-007). As Felix, I want empty rooms to switch to Eco automatically, so no comfort energy is spent on nobody.
- US-020-AC1 — Given Orion known `Vacant` since 13:00 and no booking before 13:30, When 13:10 passes, Then Orion's mode becomes Eco within 60 s and the simulated indicator receives the Eco command (BR-024).
- US-020-AC2 — Given a booking at 14:00, When 13:45 passes, Then Orion switches to Comfort (pre-conditioning).
- US-020-AC3 — Given Orion becomes `Unknown`, Then Orion switches to Comfort and never to Eco while Unknown.
- US-020-AC4 — Given any mode command, Then its target is a simulated or low-voltage indicator only (BR-025); the UI labels the indicator `SIMULATED`.

**US-021 — Mode command acknowledgement and timeout** (FEAT-007). As Felix, I want to know whether a room actually applied a mode, so the dashboard is truthful.
- US-021-AC1 — Given an Eco command, When ack arrives within 5 s, Then mode shows "Eco (confirmed)".
- US-021-AC2 — Given no ack, Then 2 retries are sent and after the last timeout mode shows "Unconfirmed" (BR-025).

**US-022 — Eco/Comfort shown on E84 LED/display** (FEAT-007). As the jury, I want to see the room mode on the real board, so the closed loop is tangible.
- US-022-AC1 — Given an E84 kit assigned to Orion, When Orion switches to Eco, Then the kit's LED/display shows Eco within 3 s and acknowledges (evidence `HW-PHYSICAL`).
- US-022-AC2 — Given the kit, Then no mains-powered device is connected or switched (BR-025; visual inspection in demo checklist).

**US-023 — Sustainability KPI dashboard (estimates)** (FEAT-008). As Sophie, I want estimated savings with their method, so I can defend the numbers.
- US-023-AC1 — Given 6 rooms with 10 Eco hours in total and power delta 0.5 kW, Then the dashboard shows "Estimate: 5.0 kWh" with formula and assumptions visible (BR-026).
- US-023-AC2 — Given 3 auto-releases recovering 2.25 h, Then "Room-hours recovered: 2.25 h" (M-01) is shown; numbers from SIMULATED rooms carry the `SIMULATED` badge.

**US-024 — Smart Room Match** (FEAT-009). As Lukas, I want a recommended room with reasons, so I can book the right room in one click.
- US-024-AC1 — Given 2 attendees at 14:00–15:00 and free rooms Vega (4), Lyra (12), Then Vega is recommended first with reasons incl. "Smallest room that fits 2" (BR-029).
- US-024-AC2 — When Lukas clicks "Book", Then the booking is created via the normal booking rules (BR-004…BR-008) and conflicts are still rejected.
- US-024-AC3 — Given no room fits, Then "No matching room" is shown with the constraint that failed.

**US-025 — Live Quiet Zones (simulated noise)** (FEAT-010). As Lukas, I want to see quiet rooms now, so I can focus.
- US-025-AC1 — Given simulated levels with a 5-min median of 38 dB(A) for Lyra, Then Lyra is listed as Quiet Zone with badge `SIMULATED` (BR-028).
- US-025-AC2 — Given no noise data for 61 s, Then the class is `Unknown`, not Quiet.

**US-026 — E84 microphone noise level** (FEAT-010). As Lukas, I want real noise levels, so Quiet Zones are trustworthy.
- US-026-AC1 — Given an E84 kit, Then it transmits only a level value per ≥ 10 s and no audio samples (broker capture, BR-028/BR-030, evidence `HW-PHYSICAL`).
- US-026-AC2 — Given the microphone is not calibrated, Then the UI labels values "relative level".

**US-027 — Potential forgotten-item alert (simulated detection)** (FEAT-011). As Emma, I want to be told privately if I may have left something, so I can retrieve it.
- US-027-AC1 — Given Emma's booking in Orion ended at 11:00 and a simulated detection with confidence 0.82 arrives at 11:12, Then only Emma receives an in-app "Potential item detected in Orion — please check" (BR-027).
- US-027-AC2 — Given confidence 0.6, Then no notification is sent.
- US-027-AC3 — Given no booking ended in the last 30 min, Then only FacilityManagers see a room-level alert; no image is stored or shown.

**US-028 — Lost & Found resolution** (FEAT-011). As Felix, I want to close item alerts, so the list stays accurate.
- US-028-AC1 — Given an alert, When Emma marks "Not mine" or Felix marks "Collected", Then the alert closes and is deleted after 7 days (BR-027).

**US-029 — On-device item detection (WONT this release).** Revisit only if INIT-T05 shows a feasible privacy-preserving model on E84.

**US-030 — One-click demo scenario and reset** (FEAT-012). As Felix (demo operator), I want to start the scripted demo and reset demo data, so rehearsals are reproducible.
- US-030-AC1 — Given FacilityManager role, When "Run ghost-booking scenario" is clicked, Then the simulator plays it and the UI shows "Demo scenario running — SIMULATED".
- US-030-AC2 — Given "Reset demo data", Then only demo seed data is restored, a confirmation is required, and an Employee gets 403.

**US-031 — Room administration (WONT this release).** Rooms are seeded.

## Traceability
| Problem | Epic | Feature | Stories | AC | Evidence |
|---|---|---|---|---|---|
| PS-1 | EPIC-002 | FEAT-002 | US-003…US-006 | in spec | TBD (QA-FEAT-002) |
| PS-1, PS-2 | EPIC-003 | FEAT-003, FEAT-005 | US-007…US-010, US-015 | spec / above | TBD (QA-FEAT-003) |
| PS-1, PS-2 | EPIC-004 | FEAT-004 | US-011…US-014 | spec / above | TBD (QA-FEAT-004) |
| PS-1 | EPIC-005 | FEAT-006 | US-016…US-019 | above | TBD |
| PS-3 | EPIC-006 | FEAT-007, FEAT-008 | US-020…US-023 | above | TBD |
| PS-1 | EPIC-007 | FEAT-009, FEAT-010 | US-024…US-026 | above | TBD |
| — | EPIC-008 | FEAT-011 | US-027…US-029 | above | TBD |
| enabler | EPIC-001, EPIC-009 | FEAT-001, FEAT-012 | US-001, US-002, US-030 | spec / above | TBD |

## Changelog
| Date | Change | IDs |
|---|---|---|
| 2026-11-27 | Backlog v1 created from product brief (INIT-T01). | EPIC-001…009, FEAT-001…013, US-001…031, BR-001…031 |
| 2026-11-27 | INIT-T01-c1 (before approval, specialist inputs): AC added US-001-AC6, US-004-AC9, US-006-AC5, US-011-AC9, US-014-AC3, US-017-AC5…AC7; US-011-AC2/AC5 reworded to backend receive time. No priority or estimate changes. | BR-005, BR-011, BR-012, BR-017, BR-020, BR-032 |
