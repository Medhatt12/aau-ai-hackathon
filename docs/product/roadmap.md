# SpacePulse — Roadmap (proposal)

| Field | Value |
|---|---|
| Owner | product-owner |
| Status | APPROVED scope (DEC-001, 2026-11-27); iterations and dates are owned by the orchestrator |
| Supersedes | nothing; refines the illustrative [iterative-mvp-roadmap.md](iterative-mvp-roadmap.md) |

Every iteration ends in an integrated, demonstrable increment and preserves previously accepted functionality. Hours are story estimates from [backlog.md](backlog.md); delivery hours follow the orchestrator re-baseline (≈ 1.5–2×). The team has **no E84 kits** (DEC-013). An optional **Live Lab spike** (≤ 6 h, embedded-engineer, parallel to ITER-01) checks whether the Infineon Live Lab can provide `HW-REMOTE` evidence for the stretch iteration.

## Now / Next / Later
| Horizon | Item | Problem / metric | Dependency | Hardware vs simulated |
|---|---|---|---|---|
| Now | Walking skeleton + sign-in (FEAT-001) | enabler / D-03 | Architecture (INIT-T02) | Simulator heartbeat |
| Now | Room booking (FEAT-002) | PS-1 / M-01 | FEAT-001 | N/A |
| Now | Live occupancy board (FEAT-003) | PS-1, PS-2 / M-06, M-08 | MQTT contract (INIT-T06) | SIMULATED |
| Now | Ghost-booking auto-release, check-in, early release (FEAT-004) | PS-1 / M-01, M-02, M-05 | FEAT-002, FEAT-003 | SIMULATED |
| Next (stretch) | Remote E84 radar presence via Live Lab (FEAT-005) | PS-2 / M-07, D-06 | Live Lab slot, spike, DEC-002 | `HW-REMOTE` target (best effort), SIMULATED fallback |
| Next (stretch) | EcoPoints with fair penalties + appeal (FEAT-006) | PS-1 / M-02, M-04 | FEAT-004 | N/A |
| Next (stretch) | Eco/Comfort mode (FEAT-007, US-020) | PS-3 / M-09, M-10 | FEAT-003 | SIMULATED indicator |
| Later | Sustainability dashboard (FEAT-008), device health (US-010), notifications (US-014) | PS-3 / M-01, M-09 | FEAT-007 | SIMULATED |
| Later | Smart Room Match (FEAT-009), Quiet Zones (FEAT-010) | PS-1 | FEAT-002, FEAT-003 | SIMULATED; Live Lab mic `HW-REMOTE` optional |
| Later | AI Lost & Found (FEAT-011, simulated detection) | delight | FEAT-003 | SIMULATED; on-device model WONT this release |
| Later | Demo control (FEAT-012) | D-01, D-02 | FEAT-003 | SIMULATED |

## Iteration mapping (committed ≈ 80 h, DEC-001)
| Iteration | Demo sentence | Stories | Story h | Delivery h (orchestrator) | Commitment |
|---|---|---|---|---|---|
| ITER-00 Executable foundation | "The stack starts with one command, a demo user signs in, a simulated device heartbeat is visible." | US-001, US-002, US-007 | 12 | 26 | Committed |
| ITER-01 First booking | "Emma finds a free room and books it; a conflicting or concurrent booking is rejected." | US-003, US-004, US-005, US-006 (+ optional Live Lab spike) | 12 | 20 (+6) | Committed; **floor trigger** if > 30 % over |
| ITER-02 Intelligent occupancy | "A booked room nobody uses is detected and released automatically, visible live; Emma can check in manually and release early." | US-008, US-009, US-011, US-012, US-013 | 17 | 26 | Committed |
| ITER-03 Responsible & efficient usage | "Reliable users earn EcoPoints, verified no-shows lose points and can appeal; empty rooms switch to Eco; a remote Live Lab E84 reports presence (`HW-REMOTE`, if available)." | US-016, US-017, US-019, US-020, US-015 (best effort) | 23 | 22 (+10 HW) | **Stretch** |
| ITER-04 Hardening & demo | "Rehearsed, reproducible demo; every value labelled SIMULATED (or HW-REMOTE)." | regression, demo script, D-01…D-07 | — | 8 | Committed (reserved before ITER-03) |

Hardening is reserved in the committed plan; ITER-03 starts only if ITER-00…ITER-02 are accepted with time left, and can be dropped without harming the core demo. Showcase items (US-023, US-010, US-014, US-018, US-021, US-030, US-024, US-025, US-026, US-022, US-027, US-028) are beyond this release's capacity.

Differences to the illustrative roadmap: rewards/penalties and Eco mode are merged into one iteration (ITER-03); the on-device Lost & Found model is WONT this release; there is no local hardware (DEC-013), so hardware evidence is at best `HW-REMOTE`.
