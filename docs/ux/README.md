# SpacePulse — UX documentation

| Field | Value |
|---|---|
| Owner | ux-designer (only writer of `docs/ux/**`) |
| Version | 1.1 (ITER-00-UX1, 2026-11-27: added sign-in-and-app-shell spec) |
| Status | Specs Draft — awaiting product-owner review; visual direction **Accepted** (DEC-011, 2026-11-27) |

Input: [product brief](../product/product-brief.md), [illustrative roadmap](../product/iterative-mvp-roadmap.md), [backlog](../product/backlog.md), features [FEAT-001](../product/features/FEAT-001-foundation-demo-access.md), [FEAT-002](../product/features/FEAT-002-room-booking.md), [FEAT-003](../product/features/FEAT-003-live-occupancy.md), [FEAT-004](../product/features/FEAT-004-ghost-booking-auto-release.md). Spec template: [ux-specification.md](../templates/ux-specification.md).

## Index
| Document | Content |
|---|---|
| [visual-direction.md](visual-direction.md) | "Calm Signal" direction: mood, typography, palette rationale, iconography, imagery and copy rules |
| [design-system.md](design-system.md) | Tokens (light/dark), contrast results, Tailwind v4 mapping, component inventory, governance |
| [journeys.md](journeys.md) | Working personas, MVP journeys and task flows (Mermaid) |
| [interaction-patterns.md](interaction-patterns.md) | IA/routes, status derivation, real-time, freshness, live regions, provenance, forms, notifications, gamification tone, privacy copy |
| [accessibility.md](accessibility.md) | WCAG 2.2 AA requirements checklist and verification plan |
| [specs/sign-in-and-app-shell.md](specs/sign-in-and-app-shell.md) | ITER-00 — Demo sign-in, app shell (header, API connection banner, evidence badge), minimal room overview, minimal Devices page (subset of admin spec) (FEAT-001 US-002). **Ready for implementation** |
| [specs/room-discovery-and-booking.md](specs/room-discovery-and-booking.md) | MVP — Find a room, availability, booking (FEAT-002) |
| [specs/my-bookings-check-in-release.md](specs/my-bookings-check-in-release.md) | MVP — My bookings, check-in, early release (FEAT-002 US-006, FEAT-004) |
| [specs/ghost-booking-auto-release-notifications.md](specs/ghost-booking-auto-release-notifications.md) | MVP — Ghost-risk warning, auto-release notification (FEAT-004) |
| [specs/live-status-board.md](specs/live-status-board.md) | MVP — Live room map / status board, projector mode (FEAT-003) |
| [specs/admin-device-health-and-simulation.md](specs/admin-device-health-and-simulation.md) | MVP — Simulation indicator; device health (FEAT-003 US-010, COULD); simulation panel (wireframe-level) |
| [specs/later-areas-wireframes.md](specs/later-areas-wireframes.md) | Wireframe-level — Sustainability dashboard, EcoPoints, Smart Room Match, Quiet Zones, Lost & Found |

Spec files are named by capability area; they reference FEAT IDs and will be renamed `specs/FEAT-###-<slug>.md` in a later version (new version, not silent change).

## Assumptions (to be confirmed)
| ID | Assumption | Confirm with |
|---|---|---|
| UX-A01 | UI language English; 24-hour clock; times in the organization's time zone (e.g. Europe/Vienna); server time is authoritative for countdowns. | product-owner |
| UX-A02 | Light theme default (projector legibility); dark theme tokens defined, implementation optional. | human |
| UX-A03 | Check-in window 10 min before to 10 min after start; warning 5 min before release. Window aligned with FEAT-004 (BR-011/BR-014); warning lead time is a UX proposal. | product-owner |
| UX-A04 | Room occupancy becomes Unknown when the last valid message is older than 30 s (FEAT-003 US-008-AC2); "Live updates paused" banner after 10 s without connection (US-009-AC5). | architect |
| UX-A05 | Demo sign-in with seeded users (Emma, Ben = Employee; Felix = FacilityManager) per FEAT-001 US-002; name and role visible in header. | — (aligned) |
| UX-A06 | Icons: Lucide (ISC licence) via `lucide-angular`; font Inter (OFL), self-hosted. | angular-developer |
| UX-A07 | Floor views are schematic grids of room tiles (no architectural floor plans) for MVP. | product-owner (UXQ-08) |
| UX-A09 | No physical E84 kit: device evidence is `HW-REMOTE` (Infineon Live Lab) at best, otherwise `SIMULATED`; the UI supports `SIMULATED` / `HW-REMOTE` / `HW-PHYSICAL`. | — (orchestrator, 2026-11-27) |
| UX-A08 | Check-in via app button; location-verified check-in out of scope (FEAT-004). | — (aligned) |

## Open UX questions for the product-owner
| ID | Question | Status |
|---|---|---|
| UXQ-01 | Warning lead time before release (UX proposes 5 min; with demo grace 1 min → warn at start). Does in-app warning belong to US-014 (COULD)? | open |
| UXQ-02 | Sensor Unknown at release time → not released, flagged "Unconfirmed — sensor unknown". | **answered** by FEAT-004 US-011-AC3 |
| UXQ-03 | EcoPoints values, deduction rule, appeal path owner (FEAT-006). MVP release only records reward eligibility (US-013-AC2) — should the UI mention it? UX proposes: "Eligible for EcoPoints" text only. | open |
| UXQ-04 | Bookable hours of day (duration 15 min–4 h, 14 days ahead, 15-min steps, max 5 future bookings are defined in FEAT-002). | partly answered |
| UXQ-05 | No names/titles of others on board or schedules. | **answered** by BR-009 (US-003-AC6, US-009-AC7) |
| UXQ-06 | Is a room-door display (PSoC Edge 4.3" screen or tablet) in scope at all? | open |
| UXQ-07 | Align with Infineon brand / Infineon Design System? | **answered**: no Infineon branding (not requested; reversible assumption) |
| UXQ-08 | Real floor plans available, or schematic grid acceptable? | open |
| UXQ-09 | Sustainability KPI baselines and targets. | open |
| UXQ-10 | Remote check-in allowed? | **answered**: yes, location verification out of scope (FEAT-004) |

## Data needs (for architect)
Room: `id, name, building, floor, capacity, equipment[]`. Availability for a time range. Per room: booking status now (`Free/Booked/Checked-in`), occupancy (`Occupied/Vacant/Unknown` + reason), `observedAt`, evidence (`SIMULATED/HW-REMOTE/HW-PHYSICAL`). Booking: `id, roomId, start, end, status (Confirmed|CheckedIn|Cancelled|Released-Early|Auto-Released|Completed)`, flag `Unconfirmed — sensor unknown`, `checkInOpensAt`, `releaseAt`, effective grace, release reason, reward eligibility. Device: `id, roomId, evidence, lastSeenAt, health`. Real-time: SignalR events for room state and booking state; snapshot for resync after reconnect; server time.
