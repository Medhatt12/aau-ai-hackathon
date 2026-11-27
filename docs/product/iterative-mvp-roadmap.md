# Iterative MVP Roadmap (illustrative)

> **Not a scope commitment.** The product-owner and orchestrator adapt this sequence to available time, verified hardware capabilities and business priorities. Every iteration ends with an integrated, demonstrable increment and must preserve previously accepted critical functionality. Integration and testing happen in every iteration.

| Iteration | Goal (demo sentence) | Indicative content | Key evidence |
|---|---|---|---|
| ITER-00 Executable foundation | "The whole stack starts with one command and reports healthy." | Reproducible dev environment; running frontend, backend, database; MQTT broker; basic simulator publishing heartbeat; health checks; executable smoke tests; CI skeleton | `podman compose up` + health checks + smoke test in CI |
| ITER-01 First booking workflow | "A user finds an available room and books it; a conflicting booking is rejected." | Room discovery, availability, reservation creation, conflict prevention, persistence, frontend-backend integration | E2E booking test; concurrency test for double booking |
| ITER-02 Intelligent occupancy | "A booked room nobody uses is detected and released automatically, visible live." | Device telemetry, real-time occupancy, live room visualization, ghost-booking detection, automatic cancellation | Simulator scenario → backend → UI within latency budget |
| ITER-03 Responsible space usage | "Users earn EcoPoints for releasing early and lose points for verified ghost bookings." | Verified penalties, rewards, early release, EcoPoints history, booking reliability | Ledger consistency tests; reward/penalty E2E |
| ITER-04 Sustainability | "Unoccupied rooms switch to Eco mode and the dashboard shows estimated savings." | Comfort/Eco modes, actuator commands with ack, energy profiles, estimated savings (labeled as estimates), sustainability dashboard | Command/ack tests; dashboard KPI definitions |
| ITER-05 Intelligent recommendations | "A user gets an explained room suggestion and books it directly." | Smart Room Match, Live Quiet Zones, explainable recommendations, direct booking | Recommendation rule tests; E2E |
| ITER-06 Embedded AI | "The device detects a potential forgotten item and the owner is notified." | Hardware-backed inference where feasible, forgotten-item detection, notifications, Lost & Found workflow | Model card with evaluation; `HW-PHYSICAL` evidence or labeled `SIMULATED` |
| ITER-07 Final hardening | "A rehearsed, reproducible end-to-end demo on hardware with simulator fallback." | Integrated demo, regression verification, hardware verification, deployment documentation, presentation readiness | Release validation report, demo script |

Hardware-dependent iterations (02, 04, 06) start with a capability verification spike by the embedded-engineer; if hardware is unavailable, the product-owner decides whether a labeled simulated MVP is acceptable (open decision `DEC-002`).
