# SpacePulse — MVP Scope

| Field | Value |
|---|---|
| Owner | product-owner |
| Status | PROPOSED — requires human confirmation of DEC-001…DEC-005 |
| Version | 1 (2026-11-27) |

## Hypothesis
We believe **employees (Emma)** will find usable rooms more often **because ghost-booked rooms are detected from privacy-preserving occupancy data and released automatically**; we will know when the demo scenario shows **≥ 1 room-hour recovered (M-01)** with **auto-release ≤ 60 s after grace expiry (M-05)**, **live update ≤ 2 s p95 (M-06)**, and **zero rooms freed on Unknown data** — in a SIMULATED environment, plus one `HW-PHYSICAL` room if the board is verified.

## Walking skeleton (Tier 0, never cut)
Simulated device → MQTT broker → backend (validation, occupancy state) → database → real-time push → web UI (signed-in user), all started with one command and covered by a CI smoke test. Stories: US-001, US-002, US-007.

## In scope (recommended 80 h band)
| Feature | Stories | Tier | Evidence class | Fallback |
|---|---|---|---|---|
| FEAT-001 Foundation & demo access | US-001, US-002 | T0 | N/A / SIMULATED heartbeat | — |
| FEAT-002 Room booking | US-003, US-004, US-005, US-006 | T1 | N/A | — |
| FEAT-003 Live occupancy | US-007, US-008, US-009 | T0/T1 | SIMULATED | — |
| FEAT-004 Ghost booking & release | US-011, US-012, US-013 | T1 | SIMULATED (HW-PHYSICAL if FEAT-005) | Simulator scenario |
| FEAT-005 E84 radar presence | US-015 | T2 (conditional) | HW-PHYSICAL target | Simulator, labelled SIMULATED; swap rule |
| FEAT-006 EcoPoints (fair) | US-016, US-017, US-019 | T2 | N/A | Drop US-017 + US-019 together |
| FEAT-007 Eco/Comfort | US-020 | T2 | SIMULATED indicator | — |

## Out of scope (this release)
| Item | Reason |
|---|---|
| Multi-tenancy, SSO, self-registration | Proposed DEC-003 / DEC-004; no hypothesis impact |
| Real HVAC/lighting/mains control | Safety constraint (BR-025) |
| Cameras, facial recognition, raw audio/video | Privacy constraint (BR-030) |
| On-device Lost & Found model (US-029) | High effort, feasibility unverified (INIT-T05) |
| Room administration UI (US-031) | Rooms seeded |
| Calendar integration, e-mail/push, mobile apps | Not needed for hypothesis |
| Auto-ending a checked-in booking when the room is vacated | Additional rule set; later candidate |
| Location-verified manual check-in | Known limitation (see below) |
| 140 h band items (FEAT-008…FEAT-012 stories) | Later horizon unless capacity is confirmed |

## Cut lines and triggers
| Band | Σ est. + 25 % | Content | Trigger |
|---|---|---|---|
| ~40 h | 33 h + 8 h = 41 h | T0 + booking + live board + auto-release | Default if DEC-001 confirms < 60 h, or if ITER-01 ends > 30 % over plan |
| ~80 h (recommended) | 64 h + 16 h = 80 h | + check-in, cancel, early release, EcoPoints with appeal, Eco mode, E84 presence | DEC-001 confirms 60–110 h |
| ~140 h | 108 h + 27 h = 135 h | + dashboard, device health, notifications, Smart Match, Quiet Zones, Lost & Found (sim), demo control | DEC-001 confirms > 110 h |

Details per story: [backlog.md](backlog.md#cut-lines-capacity-bands).

**Capacity check (80 h):** T0 + T1 = 12 h + 29 h = 41 h ≤ 60 % of 80 h (48 h) ✓.

**Hardware go/no-go:** at the end of ITER-01, if the embedded-engineer has not reported E84 radar presence as `VERIFIED`, apply the swap rule (US-015 → US-023, US-010, US-014, US-018) and present the demo as fully `SIMULATED`.

## Known limitations visible in the demo
- Seeded demo users and rooms; single organization; SQLite.
- Most or all rooms are simulated and labelled `SIMULATED`.
- Presence-based check-in cannot tell *who* is in the room (e.g., a previous meeting overrunning counts as presence).
- Manual check-in is not location-verified.
- Timers are compressed for the demo (BR-014) and displayed.
- Energy savings are estimates with stated assumptions (BR-026).

## Proposed decisions (need human confirmation)
| ID | Proposal | Rationale |
|---|---|---|
| DEC-001 (existing) | Plan for the **80 h band**; T0+T1 also fit the 40 h band | Typical 2-day hackathon team of 3–4; 40 h band protects the core demo |
| DEC-002 (existing) | **Simulated-only MVP is acceptable** if hardware is unavailable, provided every simulated value is labelled, the capability spike was attempted, and the pitch states it | Core hypothesis is testable with the simulator; honesty rule BR-018 |
| DEC-003 | **Single organization** for the MVP; no tenant UI | Multi-tenancy adds critical-mode work without demo value; architect may keep an organization identifier if cheap |
| DEC-004 | **Seeded demo users with roles** (2+ Employees, 1 FacilityManager), credentials from environment variables, simple sign-in | Real authentication/authorization on the backend without SSO effort; no secrets in repo |
| DEC-005 | Capacity band assumption = 80 h until DEC-001 is answered | Needed to plan iterations now |
| DEC-006 | Unknown occupancy at grace expiry → **no auto-release** (booking flagged "Unconfirmed") | "Unknown is never free"; avoids wrongful releases |
| DEC-007 | Unknown occupancy → **Comfort** mode (fail-safe) | People may be present; energy loss preferable to discomfort |
| DEC-008 | Configurable, displayed demo timers | 10-min grace is too long for a 5-min demo |
| DEC-009 | Penalties ship only together with the appeal workflow | Fairness requirement in brief/assignment |

DEC-003…DEC-009 are proposed IDs; the orchestrator records them in the delivery state and may assign different IDs if other agents proposed conflicting numbers.

## Answers to specialist questions (INIT-T01-c1)
| Ref | Decision |
|---|---|
| UXQ-01 | Warning 5 min before grace expiry (demo grace < 5 min: at booking start). The warning and the release notice both belong to US-014 (COULD, first swap-in); not in the 80 h core. US-014-AC3 added. |
| UXQ-03 | Do **not** show "Eligible for EcoPoints" before FEAT-006 is delivered — no promises about features that don't exist yet. Eligibility is recorded silently (US-013-AC2). |
| UXQ-04 | Bookable hours 07:00–22:00, every day, organization timezone, configurable (BR-005 v2, US-004-AC9). |
| UXQ-06 | No room-door display / kiosk in the MVP. The E84 display is only used as the Eco/Comfort indicator (US-022, COULD). |
| UXQ-08 | A schematic grid of room tiles is accepted; no real floor plans. |
| IoT | 10 s publish interval and 30 s staleness confirmed; people count dropped from the MVP (BR-017 v2). |
| ADR-0006 | Decisions use backend receive time (BR-011 v2). |
| Security F-04 / F-05 | Accepted: BR-032 retention; BR-012/BR-020 v2 (skew/late/reboot ⇒ Unverified, manual override, evidence snapshot, penalty flag off until US-019 verified). |

## Open product questions
| # | Question | Proposed owner |
|---|---|---|
| Q1 | Hackathon judging criteria and weights? | human |
| Q2 | Time box and team capacity (DEC-001)? | human |
| Q3 | Number of E84 kits and verified sensors (radar, mic, display, Wi-Fi)? | embedded-engineer → human |
| Q4 | Real organization context (university vs office) and timezone? | human |
| Q5 | Should a checked-in room that becomes vacant for 15 min end the booking automatically? | product-owner (later) |
| Q6 | Are point values (+5/+10/−15, caps) acceptable to stakeholders, or should penalties be disabled entirely for the demo? | human |
| Q7 | Is a demo-reset function acceptable in the demo environment (only demo seed data)? | human |
