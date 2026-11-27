# SpacePulse — Product Brief (stakeholder input)

> Status: **input, not approved scope.** The product-owner turns this into vision, personas, roadmap and backlog during product initialization. Recorded 2026-11-27 from the project owner's brief.

## Context
SpacePulse is an intelligent space management platform developed for an Infineon hackathon. It combines room booking with real-time, privacy-preserving occupancy sensing on Infineon PSoC Edge E84 hardware to reduce wasted space and energy and encourage responsible space usage.

## Requested capability areas
| Area | Description (stakeholder wording, condensed) |
|---|---|
| Booking | Room booking and reservation management |
| Occupancy | Real-time occupancy detection from devices |
| Hardware | Infineon PSoC Edge E84 integration, embedded AI |
| Device communication | MQTT telemetry, commands and acknowledgements |
| Ghost bookings | Detect booked-but-unused rooms and cancel automatically |
| Auto release | Release rooms automatically / early release |
| Energy | Room energy optimization (Comfort / Eco modes), estimated savings |
| Sustainability | Sustainability analytics and dashboards |
| Gamification | Positive rewards (EcoPoints) and negative penalties (e.g. verified ghost bookings), booking reliability |
| Smart Room Match | Explainable room recommendations with direct booking |
| AI Lost & Found | Potential forgotten-item detection and notification workflow |
| Live Quiet Zones | Noise-aware quiet-space discovery |
| Dashboards | Real-time dashboards |
| Simulation | Hardware and software simulation (device simulator) |

## Constraints stated by the stakeholder
- Hackathon time box; every iteration must be a working, demonstrable increment.
- Privacy: no facial recognition, no unnecessary surveillance, no raw audio or video transmission.
- Prototype must not control mains-powered equipment or building safety systems.
- Simulated functionality must never be presented as physical hardware functionality.
- Proposed stack: Angular, ASP.NET Core modular monolith, EF Core + SQLite, SignalR, MQTTnet, Mosquitto, Python simulator, Podman with compose (replacing Docker per the project owner, 2026-11-27), GitHub Actions.

## Open questions for product discovery
- Target users and organization model (single organization vs multi-tenant from day one)?
- Authentication approach for the hackathon demo?
- Which hardware sensors are available on the team's kit(s) and how many boards?
- Judging criteria of the hackathon (to weight value)?
- Time box and team capacity?
