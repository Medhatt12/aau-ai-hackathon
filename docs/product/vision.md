# SpacePulse — Product Vision

| Field | Value |
|---|---|
| Status | DRAFT — awaiting human approval (INIT-T01) |
| Owner | product-owner |
| Version | 1 (2026-11-27) |
| Source | [product-brief.md](product-brief.md) (stakeholder input) |

## Vision sentence
**Every booked room is a used room:** SpacePulse makes room bookings reflect real, privacy-preserving occupancy, so wasted rooms are released for colleagues within minutes and empty rooms stop consuming comfort energy.

## Problem statements
| ID | Problem |
|---|---|
| PS-1 | Employees and students struggle to find a free room because bookings do not reflect real occupancy; rooms booked "just in case" stay empty while others search, which wastes room-hours (`ASSUMPTION`: typical ghost-booking rates of 20–40 % reported in industry surveys; no local baseline yet). |
| PS-2 | Facility managers cannot see actual room usage without invasive surveillance (cameras), so they cannot reclaim unused space or right-size rooms. |
| PS-3 | Empty rooms are kept at comfort conditions (heating/cooling/lighting), which wastes energy that nobody measures per room. |

## Value proposition
| For | Who | SpacePulse | Unlike |
|---|---|---|---|
| Employees / students | need a room now | shows which rooms are *really* free and frees ghost-booked rooms automatically | calendars that only know about reservations |
| Facility managers | must use space and energy efficiently | provides room-level occupancy, automatic release, Eco/Comfort recommendations and estimated savings | camera-based or badge-based tracking |
| Organization | wants responsible behavior | rewards reliable booking behavior (EcoPoints) with fair, appealable penalties | blunt no-show penalties |

## Differentiators
1. **Privacy by design on the edge:** the Infineon PSoC Edge E84 derives results on the device (presence, noise level, potential item) — no cameras, no facial recognition, no raw audio/video leaves the device ([BR-030](business-rules.md)).
2. **Honest data:** missing or stale sensor data is shown as *Unknown* and never frees a room or punishes a user ([BR-016](business-rules.md)).
3. **Closed loop:** booking → sensing → release → reward → energy mode → savings, demonstrable end to end.
4. **Simulator parity:** every hardware capability has a labelled simulated fallback ([BR-018](business-rules.md)).

## Target users
See [personas.md](personas.md): Emma (employee / booker), Lukas (focus worker / student), Felix (facility manager), Sophie (sustainability lead). Hackathon jury is a stakeholder, not a persona.

## Stakeholders
| Stakeholder | Interest | Influence | Must see to say "yes" |
|---|---|---|---|
| Project owner (team lead) | Win the hackathon with a credible product | H | Working end-to-end demo, honest scope |
| Hackathon jury / Infineon | Innovative, technically sound use of PSoC Edge E84 + embedded AI | H | Real hardware in the loop (or clearly labelled simulation), privacy, sustainability impact |
| Facility management (proxy) | Utilization, energy, low operating effort | M | Automatic release, dashboard KPIs |
| Employees / students (proxy) | Find rooms fast, no surveillance | M | Simple booking, fair rules |

## Brief extraction
| # | Requirement (brief wording, condensed) | Class | Where handled |
|---|---|---|---|
| R1 | Room booking and reservation management | MUST | EPIC-002 / FEAT-002 |
| R2 | Real-time occupancy detection from devices | MUST | EPIC-003 / FEAT-003, FEAT-005 |
| R3 | PSoC Edge E84 integration, embedded AI | SHOULD (stretch; no kits — `HW-REMOTE` via Infineon Live Lab at best, DEC-013) | FEAT-005, FEAT-007 (US-022), FEAT-010 (US-026), FEAT-011 (US-029) |
| R4 | MQTT telemetry, commands and acknowledgements | MUST (telemetry) / SHOULD (commands) | FEAT-003, FEAT-007 — contract detail owned by architect/iot-engineer |
| R5 | Detect ghost bookings and cancel automatically | MUST | FEAT-004 |
| R6 | Auto release / early release | MUST | FEAT-004 |
| R7 | Comfort / Eco modes, estimated savings | SHOULD | FEAT-007, FEAT-008 |
| R8 | Sustainability analytics and dashboards | COULD | FEAT-008 |
| R9 | EcoPoints rewards and penalties for verified ghost bookings, reliability | SHOULD | FEAT-006 |
| R10 | Smart Room Match with explanations and direct booking | COULD | FEAT-009 |
| R11 | AI Lost & Found | COULD (simulated) / WONT (on-device model this release) | FEAT-011 |
| R12 | Live Quiet Zones | COULD | FEAT-010 |
| R13 | Real-time dashboards | MUST (live board) | FEAT-003 |
| R14 | Hardware and software simulation | MUST | FEAT-003 (US-007) |
| C1 | Every iteration is a working, demonstrable increment | MUST | [roadmap.md](roadmap.md) |
| C2 | No facial recognition, no unnecessary surveillance, no raw audio/video transmission | MUST | BR-030, BR-027, BR-028 |
| C3 | No control of mains-powered equipment or building safety systems | MUST | BR-025 |
| C4 | Simulated functionality never presented as physical | MUST | BR-018 |

## Non-goals (this release)
| Non-goal | Reason |
|---|---|
| Multi-tenant SaaS (tenant onboarding, tenant admin) | Single demo organization suffices (DEC-003, accepted) |
| SSO / self-registration / password reset | Demo uses seeded users (DEC-004, accepted) |
| Control of real HVAC, lighting, mains or building automation (BACnet/KNX) | Safety constraint C3 |
| Cameras, facial recognition, person identification or per-person tracking | Privacy constraint C2 |
| Calendar integrations (Outlook/Google/Exchange) | Not needed to prove the hypothesis |
| Native mobile apps, email/push notifications | Responsive web + in-app notifications suffice |
| Desk booking, visitor management, catering | Out of brief |
| Certified energy/CO2 accounting | Savings are estimates only (BR-026) |
| Room administration UI (create/edit rooms) | Rooms are seeded (FEAT-013 = WONT) |

## Success metrics
Defined in [success-metrics.md](success-metrics.md). North star: **room-hours recovered per week**.

## Assumptions
- `ASSUMPTION:` organization is a university/office campus in Austria (repo "aau"; Infineon Villach); timezone Europe/Vienna (BR-003).
- `ASSUMPTION:` one to two E84 kits at most; most rooms are simulated.
- `ASSUMPTION:` judging weighs innovation, technical depth incl. Infineon hardware use, impact/sustainability and demo quality (judging criteria unknown — open question Q1).
- Team capacity ~80 developer-hours (DEC-001, accepted).
- The team has no E84 kits; hardware evidence is at best `HW-REMOTE` via the Infineon Live Lab (DEC-013).

## Open questions
See the list in [mvp-scope.md](mvp-scope.md#open-product-questions).
