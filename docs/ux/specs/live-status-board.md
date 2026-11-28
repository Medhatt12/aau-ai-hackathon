# UX Spec — Live room map / status board

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 |
| Feature / Stories | [FEAT-003](../../product/features/FEAT-003-live-occupancy.md) US-008 (display), US-009; FEAT-004 US-011/US-013 (board reactions) |
| Status | Draft |

## Audience and questions
| Audience | Questions |
|---|---|
| Facility lead (Felix) | Which rooms are free/used right now? Which bookings are at ghost risk? Which rooms have no data? |
| Judge/demo | Does the system react live to the sensor? What is simulated? |
| Booker (Emma) | Where is a free room right now? |

## Screens
| Screen | Route | Primary action |
|---|---|---|
| Live status (interactive) | `/live` | Select room → drawer |
| Board mode (projector) | `/live?mode=board` | none (view only; Exit board mode) |

## Wireframe — board mode 1920×1080
```
┌──────────────────────────────────────────────────────────────────────────────────────┐
│ SpacePulse · Live · Building A     10:12   ● Live · updated 3 s ago  [SIMULATION ACTIVE] │
├──────────────────────────────────────────────────────────────────────────────────────┤
│  2 Free   1 Occupied   1 Booked   1 Awaiting check-in   1 Unknown  · 5 of 6 reporting   │
├───────────────────────────────────────────────────────────────┬──────────────────────┤
│ Floor 2                                                       │ Recent changes        │
│ ┌────────────┐ ┌────────────┐ ┌────────────┐ ┌ ─ ─ ─ ─ ─ ─┐   │ 10:10 Orion           │
│ │ Vega   SIM │ │ Lyra   SIM │ │ Orion  SIM │ ╎ Atlas ╱╱╱╱ ╎   │  auto-released       │
│ │ ✓ Free     │ │ ● Occupied │ │ ⧗ Awaiting │ ╎ ? Unknown  ╎   │ 10:08 Vega            │
│ │ Booking:   │ │ Booking:   │ │ check-in   │ ╎ No sensor  ╎   │  released early      │
│ │  Free      │ │  Booked    │ │ rel. 10:10 │ ╎ Booking:   ╎   │                      │
│ │ Vacant·3 s │ │ Occup.·1 s │ │ Vacant·2 s │ ╎  Free      ╎   │ Ghost risk now        │
│ │ 6 seats    │ │ 8 seats    │ │ 6 seats    │ ╎ 4 seats    ╎   │ Orion · rel. 10:10    │
│ └────────────┘ └────────────┘ └────────────┘ └ ─ ─ ─ ─ ─ ─┘   │                      │
└───────────────────────────────────────────────────────────────┴──────────────────────┘
```
Each tile shows (US-009-AC1): name, capacity, headline status, **booking status now** (`Free` / `Booked` / `Checked-in`), **occupancy** (`Occupied` / `Vacant` / `Unknown`), evidence badge (`SIMULATED` / `HW-REMOTE` / `HW-PHYSICAL`), last-updated time. Others' bookings: "Booked" only (US-009-AC7).

Interactive `/live` (desktop): same plus floor filter, "List view" toggle, "Pause live updates", "Announce changes" toggle; tile → right drawer (StatusBadge, OccupancyIndicator + freshness, current/next booking window without names, evidence, device link for FacilityManager).

## Components
StatusBadge (board size), OccupancyIndicator (aggregate + presence), SimulatedBadge, FreshnessLabel, LiveConnectionBanner, RoomCard `tile` variant (2 px status border, dashed + hatch for Unknown, min 200×140 px at board, fixed positions), change feed list.

## Visual hierarchy and copy
Counts strip → ghost-risk list (exceptions first) → grid → recent changes. Unknown reasons: "No sensor" (US-008-AC6), "No data since 10:02".

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| mobile | Counts as 2-column list; tiles become list rows (name, headline, booking, occupancy, updated) |
| tablet | 3-column tile grid; feed below |
| desktop | Grid 4–6 columns + right rail |
| room display / kiosk (board, 3xl) | 125 % type, 6–8 columns, right rail 400 px, header clock, light theme |

## States
| State | Behavior and copy |
|---|---|
| Loading | Count skeletons + tile skeletons in final positions |
| Empty | "No rooms configured yet." |
| Error | "Couldn't load live status. Retry." — tiles never shown with a status |
| Disconnected / stale real-time data | After 10 s: banner (board: large pill) "Live updates paused"; values marked "as of 10:02"; occupancy older than 30 s → Unknown; on reconnect automatic refresh (US-009-AC5) |
| Unknown sensor state | Dashed hatched tile, "Unknown" text + reason, counted in "Unknown"; coverage "5 of 6 reporting" (US-009-AC3) |
| Partial | Coverage shown; never extrapolated |

## Accessibility (WCAG 2.2 AA)
- Keyboard flow: controls → floor `h2` → list of tile buttons (interactive mode); board mode tiles are non-interactive list items.
- Focus management: drawer is a dialog; focus returns to the tile.
- Screen reader announcements: off by default; toggle → ≤ 1 summary per 30 s.
- Contrast / non-color indicators: headline label + icon + border style; full list/table view alternative (Room, Status, Booking, Occupancy, Updated, Evidence).
- Reduced motion: static "Changed 10:12" marker instead of highlight; "Pause live updates" control (2.2.2).

## Motion
One-shot highlight 1.2 s on status change; no ticker or auto-scroll.

## AC traceability
US-009-AC1 (tile content), AC2 (≤ 2 s update, throttling ≤ 1/s/tile doesn't add delay beyond 1 s), AC3 (Unknown distinct), AC4 (booking → Free), AC5 (banner, stale, auto-refresh), AC6 (SIMULATED badges), AC7 (no names); US-008-AC2/AC6 (Unknown reasons).

## Open questions
UXQ-08 floor plans; estimated energy on board only after the Sustainability area (labelled Estimated).
