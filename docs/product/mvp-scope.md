# SpacePulse — MVP Scope

| Field | Value |
|---|---|
| Owner | product-owner |
| Status | APPROVED — decisions accepted by the human on 2026-11-27; hardware fact DEC-013 applied |
| Version | 2 (2026-11-27, INIT-c3) |

## Hypothesis
We believe **employees (Emma)** will find usable rooms more often **because ghost-booked rooms are detected from privacy-preserving occupancy data and released automatically**; we will know when the demo scenario shows **≥ 1 room-hour recovered (M-01)** with **auto-release ≤ 60 s after grace expiry (M-05)**, **live update ≤ 2 s p95 (M-06)**, and **zero rooms freed on Unknown data** — in a `SIMULATED` environment. The team has **no E84 kits** (DEC-013); `HW-PHYSICAL` evidence is not achievable. Hardware evidence is best effort only: `HW-REMOTE` via the Infineon Live Lab (stretch).

## Walking skeleton (Tier 0, never cut)
Simulated device → MQTT broker → backend (validation, occupancy state) → database → real-time push → web UI (signed-in user), all started with one command and covered by a CI smoke test. Stories: US-001, US-002, US-007.

## In scope
**Committed (ITER-00…ITER-02 + hardening, DEC-001):**

| Feature | Stories | Tier | Evidence class | Fallback |
|---|---|---|---|---|
| FEAT-001 Foundation & demo access | US-001, US-002 | T0 | N/A / SIMULATED heartbeat | — |
| FEAT-002 Room booking | US-003, US-004, US-005, US-006 | T1 | N/A | — |
| FEAT-003 Live occupancy | US-007, US-008, US-009 | T0/T1 | SIMULATED | — |
| FEAT-004 Ghost booking & release | US-011, US-012, US-013 | T1 | SIMULATED | Simulator scenario |

**Stretch (ITER-03, only if the committed scope is accepted with time left):**

| Feature | Stories | Tier | Evidence class | Fallback |
|---|---|---|---|---|
| FEAT-006 EcoPoints (fair) | US-016, US-017, US-019 | T2 | N/A | Drop US-017 + US-019 together (DEC-009) |
| FEAT-007 Eco/Comfort | US-020 | T2 | SIMULATED indicator | — |
| FEAT-005 Remote E84 radar presence | US-015 | T2 (best effort) | `HW-REMOTE` target (Infineon Live Lab) | SIMULATED; swap rule |

## Out of scope (this release)
| Item | Reason |
|---|---|
| Multi-tenancy, SSO, self-registration | DEC-003 / DEC-004 (accepted); no hypothesis impact |
| Any `HW-PHYSICAL` evidence; E84 in a demo room | No kits available (DEC-013) |
| Real HVAC/lighting/mains control | Safety constraint (BR-025) |
| Cameras, facial recognition, raw audio/video | Privacy constraint (BR-030) |
| On-device Lost & Found model (US-029) | High effort, feasibility unverified (INIT-T05) |
| Room administration UI (US-031) | Rooms seeded |
| Calendar integration, e-mail/push, mobile apps | Not needed for hypothesis |
| Auto-ending a checked-in booking when the room is vacated | Additional rule set; later candidate |
| Location-verified manual check-in | Known limitation (see below) |
| Showcase items (FEAT-008…FEAT-012 stories) | Later horizon; beyond ~80 h capacity |

## Cut lines and triggers
Story estimates are unchanged. Delivery hours follow the orchestrator re-baseline (≈ 1.5–2× story hours incl. scaffolding, review, QA, integration and correction loops; see `docs/delivery/reports/INIT-product-initialization.md`, section "Estimation re-baseline").

| Line | Story h | Delivery h (orchestrator) | Content | Trigger |
|---|---|---|---|---|
| Floor (protect the demo) | 33 h | ≈ 60 h | T0 + booking + live board + auto-release (drop US-006, US-012, US-013) | ITER-01 ends > 30 % over its delivery estimate |
| **Committed (~80 h, DEC-001)** | **41 h** | **72 h + 8 h hardening = 80 h** (+ 6 h optional Live Lab spike) | ITER-00…ITER-02 + hardening | Default plan |
| Stretch | + 23 h (13 h + US-015 10 h) | + ≈ 32 h (≈ 110–118 h total) | ITER-03: EcoPoints + appeal, Eco mode, remote E84 (`HW-REMOTE`) | Committed scope accepted and time left |
| Showcase | + 44 h | not planned | Dashboard, device health, notifications, Smart Match, Quiet Zones, Lost & Found (sim), demo control | Only if capacity changes (new DEC) |

If the committed line runs over: cut US-006-AC5 (retention) first, then US-013 (early release).

Details per story: [backlog.md](backlog.md#cut-lines-capacity-bands).

**Capacity check (committed):** T0 + T1 = 41 h story ≈ 72 h delivery ≤ 80 h; hardening 8 h reserved.

**Hardware rule (DEC-013):** no local kits, so `HW-PHYSICAL` is out of scope. A Live Lab feasibility spike (≤ 6 h, embedded-engineer) may run in parallel to ITER-01. US-015 is attempted only in the stretch iteration and only if a Live Lab slot is confirmed and the spike shows derived radar presence can be observed. Otherwise the demo is fully `SIMULATED` (DEC-002) and the stretch hours go to US-023 (4 h) + US-010 (2 h) + US-014 (2 h) + US-018 (2 h).

## Known limitations visible in the demo
- Seeded demo users and rooms; single organization; SQLite.
- All on-site rooms are simulated and labelled `SIMULATED`. A Live Lab board (if used) senses Infineon's remote lab, not our demo room; it appears only as a separate room "Live Lab (remote)" labelled `HW-REMOTE`.
- Presence-based check-in cannot tell *who* is in the room (e.g., a previous meeting overrunning counts as presence).
- Manual check-in is not location-verified.
- Timers are compressed for the demo (BR-014) and displayed.
- Energy savings are estimates with stated assumptions (BR-026).

## Decisions (accepted by the human 2026-11-27)
| ID | Decision | Rationale |
|---|---|---|
| DEC-001 | Plan ~80 developer-hours; committed scope ITER-00…ITER-02 + hardening, ITER-03 stretch (orchestrator re-baseline) | Delivery ≈ 1.5× story estimates |
| DEC-002 | **Simulated-only MVP is acceptable** if hardware is unavailable, provided every simulated value is labelled, the capability spike was attempted, and the pitch states it | Core hypothesis is testable with the simulator; honesty rule BR-018 |
| DEC-003 | **Single organization** for the MVP; no tenant UI | Multi-tenancy adds critical-mode work without demo value; architect may keep an organization identifier if cheap |
| DEC-004 | **Seeded demo users with roles** (2+ Employees, 1 FacilityManager), credentials from environment variables, simple sign-in | Real authentication/authorization on the backend without SSO effort; no secrets in repo |
| DEC-005 | SUPERSEDED by DEC-001 (capacity answered) | — |
| DEC-006 | Unknown occupancy at grace expiry → **no auto-release** (booking flagged "Unconfirmed") | "Unknown is never free"; avoids wrongful releases |
| DEC-007 | Unknown occupancy → **Comfort** mode (fail-safe) | People may be present; energy loss preferable to discomfort |
| DEC-008 | Configurable, displayed demo timers | 10-min grace is too long for a 5-min demo |
| DEC-009 | Penalties ship only together with the appeal workflow | Fairness requirement in brief/assignment |

| DEC-013 (fact) | The team has **no E84 kits**; remote access via Infineon Live Lab (TenXer) is possible but slot availability is uncertain → best case `HW-REMOTE`, default `SIMULATED` | Hardware evidence classes adjusted (US-015, US-022, US-026) |

IDs as recorded by the orchestrator in the delivery state.

## Answers to specialist questions (INIT-T01-c1)
| Ref | Decision |
|---|---|
| UXQ-01 | Warning 5 min before grace expiry (demo grace < 5 min: at booking start). The warning and the release notice both belong to US-014 (COULD, first swap-in); not in the committed scope. US-014-AC3 added. |
| UXQ-03 | Do **not** show "Eligible for EcoPoints" before FEAT-006 is delivered — no promises about features that don't exist yet. Eligibility is recorded silently (US-013-AC2). |
| UXQ-04 | Bookable hours 07:00–22:00, every day, organization timezone, configurable (BR-005 v2, US-004-AC9). |
| UXQ-06 | No room-door display / kiosk in the MVP. The remote Live Lab E84 display may only be used as an Eco/Comfort indicator (US-022, COULD, `HW-REMOTE`). |
| UXQ-08 | A schematic grid of room tiles is accepted; no real floor plans. |
| IoT | 10 s publish interval and 30 s staleness confirmed; people count dropped from the MVP (BR-017 v2). |
| ADR-0006 | Decisions use backend receive time (BR-011 v2). |
| Security F-04 / F-05 | Accepted: BR-032 retention; BR-012/BR-020 v2 (skew/late/reboot ⇒ Unverified, manual override, evidence snapshot, penalty flag off until US-019 verified). |

## Open product questions
| # | Question | Proposed owner |
|---|---|---|
| Q1 | Hackathon judging criteria and weights? | human |
| Q2 | ~~Time box and team capacity~~ — ANSWERED: ~80 h (DEC-001) | human |
| Q3 | ~~Number of E84 kits~~ — ANSWERED: none (DEC-013). Open: Live Lab slot availability and whether derived output can be forwarded to SpacePulse | embedded-engineer |
| Q4 | Real organization context (university vs office) and timezone? | human |
| Q5 | Should a checked-in room that becomes vacant for 15 min end the booking automatically? | product-owner (later) |
| Q6 | Are point values (+5/+10/−15, caps) acceptable to stakeholders, or should penalties be disabled entirely for the demo? | human |
| Q7 | Is a demo-reset function acceptable in the demo environment (only demo seed data)? | human |
