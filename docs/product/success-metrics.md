# SpacePulse — Success Metrics

Baselines are `UNKNOWN` (no pilot data). During the hackathon all product metrics are measured on **SIMULATED** data unless explicitly marked `HW-REMOTE` (Infineon Live Lab; the team has no E84 kits, so `HW-PHYSICAL` is not achievable, DEC-013); demo numbers must state their evidence class. Sustainability figures are **estimates** (BR-026) and must be labelled "Estimate" wherever shown.

## North-star metric
| ID | Metric | Formula | Source | Baseline | Target (demo) | Target (pilot, later) |
|---|---|---|---|---|---|---|
| M-01 | Room-hours recovered per week | Σ over auto-released and early-released bookings of (original booking end − release time), in hours | Booking lifecycle events (auto-release, early release) | UNKNOWN | ≥ 1 recovered room-hour shown in the demo scenario | ≥ 15 % of booked room-hours |

## Supporting product metrics
| ID | Metric | Formula | Source | Target | Measurable with SIMULATED only? |
|---|---|---|---|---|---|
| M-02 | Ghost-booking rate | verified ghost bookings ÷ bookings whose check-in window ended | Booking + check-in events | Trend down week over week (pilot) | Yes |
| M-03 | Check-in rate | bookings checked in (manual or presence) ÷ bookings whose check-in window ended | Check-in events | ≥ 80 % (pilot) | Yes |
| M-04 | Wrongful release rate | auto-releases whose penalty appeal was upheld, or reported by booker as wrong ÷ auto-releases | Appeals (FEAT-006) | 0 in demo; < 5 % pilot | Yes |
| M-05 | Auto-release latency | p95 of (release time − grace expiry) | Booking events | ≤ 60 s | Yes |
| M-06 | Live update latency | p95 of (UI render time − backend receipt time) for occupancy changes; ≥ 20 samples | Test instrumentation | ≤ 2 s | Yes |
| M-07 | Hardware-to-UI latency (remote) | p95 of (UI render − backend receipt) for Live Lab board state changes, ≥ 10 samples | Live Lab session + UI timestamps | ≤ 3 s | No — `HW-REMOTE` only (stretch) |
| M-08 | Unknown-state share | room-minutes in Unknown ÷ total room-minutes | Occupancy state history | < 5 % in demo with all devices online | Yes |
| M-09 | Estimated energy saved (Estimate) | Σ rooms (Eco hours × configured power delta kW) — BR-026 | Mode history + room config | Shown with method; no accuracy claim | Yes |
| M-10 | Eco share | room-hours in Eco ÷ room-hours outside bookings | Mode history | Reported (no target) | Yes |

## Demo / judging metrics
| ID | Metric | Formula / check | Source | Target |
|---|---|---|---|---|
| D-01 | Demo completes end to end | Scripted demo run (book → ghost → auto-release → re-book → early release) completes without manual DB edits or restarts | Demo rehearsal log | 3 consecutive successful rehearsals |
| D-02 | Demo duration | Wall-clock time of the scripted scenario with demo timers (BR-014) | Stopwatch | ≤ 5 min |
| D-03 | Startup | Time from single start command to all services healthy on a prepared machine | Startup log | ≤ 90 s (images present) |
| D-04 | Labelling honesty | Screens showing sensor-derived data with an evidence-class badge ÷ such screens | UI review checklist | 100 % |
| D-05 | Privacy | Payload fields from devices that contain raw audio/video/image data | Contract schema + broker capture | 0 |
| D-06 | Hardware in the loop | A remote Infineon Live Lab E84 feeds the "Live Lab (remote)" room in the demo or in recorded evidence | Hardware evidence `HW-REMOTE` | Best effort (stretch); otherwise the demo is stated as fully SIMULATED (DEC-002, DEC-013) |
| D-07 | Regression | Automated tests passing at final integration | CI run | 100 % of mandatory suites |

## Anti-metrics (do not optimize)
Number of EcoPoints awarded, page views, number of features. Penalty counts are monitored only for fairness (M-04), never as a success target.
