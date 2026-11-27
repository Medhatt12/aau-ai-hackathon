# SpacePulse — Roadmap (proposal)

| Field | Value |
|---|---|
| Owner | product-owner |
| Status | PROPOSED — iterations are owned by the orchestrator; dates depend on DEC-001 |
| Supersedes | nothing; refines the illustrative [iterative-mvp-roadmap.md](iterative-mvp-roadmap.md) |

Every iteration ends in an integrated, demonstrable increment and preserves previously accepted functionality. Hours are story estimates (excl. 25 % buffer) from [backlog.md](backlog.md). A **hardware track** (capability spike INIT-T04 → US-015) runs in parallel from ITER-00 and merges when the board is verified.

## Now / Next / Later
| Horizon | Item | Problem / metric | Dependency | Hardware vs simulated |
|---|---|---|---|---|
| Now | Walking skeleton + sign-in (FEAT-001) | enabler / D-03 | Architecture (INIT-T02) | Simulator heartbeat |
| Now | Room booking (FEAT-002) | PS-1 / M-01 | FEAT-001 | N/A |
| Now | Live occupancy board (FEAT-003) | PS-1, PS-2 / M-06, M-08 | MQTT contract (INIT-T06) | SIMULATED |
| Now | Ghost-booking auto-release, check-in, early release (FEAT-004) | PS-1 / M-01, M-02, M-05 | FEAT-002, FEAT-003 | SIMULATED |
| Next | E84 radar presence (FEAT-005) | PS-2 / M-07, D-06 | INIT-T04, DEC-002 | HW-PHYSICAL target, SIMULATED fallback |
| Next | EcoPoints with fair penalties + appeal (FEAT-006) | PS-1 / M-02, M-04 | FEAT-004 | N/A |
| Next | Eco/Comfort mode (FEAT-007, US-020) | PS-3 / M-09, M-10 | FEAT-003 | SIMULATED indicator |
| Later | Sustainability dashboard (FEAT-008), device health (US-010), notifications (US-014) | PS-3 / M-01, M-09 | FEAT-007 | SIMULATED |
| Later | Smart Room Match (FEAT-009), Quiet Zones (FEAT-010) | PS-1 | FEAT-002, FEAT-003 | SIMULATED; mic HW-PHYSICAL optional |
| Later | AI Lost & Found (FEAT-011, simulated detection) | delight | FEAT-003 | SIMULATED; on-device model WONT this release |
| Later | Demo control (FEAT-012) | D-01, D-02 | FEAT-003 | SIMULATED |

## Proposed iteration mapping (80 h band)
| Iteration | Demo sentence | Stories | Σ h | Band checkpoint |
|---|---|---|---|---|
| ITER-00 Executable foundation | "The stack starts with one command, a demo user signs in, a simulated device heartbeat is visible." | US-001, US-002, US-007 | 12 | — |
| ITER-01 First booking | "Emma finds a free room and books it; a conflicting or concurrent booking is rejected." | US-003, US-004, US-005, US-006 | 12 | **Hardware go/no-go decision** at end (swap rule) |
| ITER-02 Intelligent occupancy | "A booked room nobody uses is detected and released automatically, visible live; Emma can check in manually and release early." | US-008, US-009, US-011, US-012, US-013 | 17 | **40 h band complete** (minus US-006/012/013) |
| ITER-03 Responsible & efficient usage | "Reliable users earn EcoPoints, verified no-shows lose points and can appeal; empty rooms switch to Eco; one room is driven by a real E84." | US-016, US-017, US-019, US-020, US-015 (hardware track merge) | 23 | **80 h band complete** |
| ITER-04 Sustainability & transparency (140 h band) | "Sophie sees estimated savings; Felix sees device health; Emma is notified of releases." | US-023, US-010, US-014, US-018, US-021, US-030 | 16 | — |
| ITER-05 Smart discovery & AI (140 h band) | "Lukas gets an explained quiet-room suggestion; a forgotten item is flagged privately." | US-024, US-025, US-026, US-022, US-027, US-028 | 28 | **140 h band complete** |
| ITER-06 Final hardening | "Rehearsed, reproducible demo with labelled simulator fallback." | regression, demo script, D-01…D-07 | buffer | — |

With the **40 h band**, stop after ITER-02 (without US-006, US-012, US-013) and go to hardening. With the **80 h band**, stop after ITER-03 and go to hardening.

Differences to the illustrative roadmap: rewards/penalties and Eco mode are merged into one iteration (ITER-03) to reduce iteration overhead; on-device Lost & Found model is WONT this release; hardware is a parallel track instead of gating ITER-02.
