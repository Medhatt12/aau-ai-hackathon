# UX Spec — Device health and simulation indicator

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 |
| Feature / Stories | [FEAT-003](../../product/features/FEAT-003-live-occupancy.md) US-009-AC6 (evidence badges), US-010 (COULD — device health); [FEAT-001](../../product/features/FEAT-001-foundation-demo-access.md) US-001-AC3 (simulated device last-seen) |
| Status | Draft — indicator: MVP; device health: COULD; simulation panel: wireframe-level |

## Screens
| Screen | Route | Primary action |
|---|---|---|
| Global simulation indicator | header (all routes) | Open details |
| Devices | `/admin/devices` (FacilityManager) | Inspect device; filter offline |
| Simulation (wireframe-level) | `/admin/simulation` | Run demo scenario |

## Global simulation indicator
- Header pill "SIMULATION ACTIVE" (SimulatedBadge global) whenever any data in view is simulated; button opens popover: "Some sensor data is produced by the SpacePulse device simulator, not physical hardware. Simulated rooms are marked SIMULATED." + link "See devices" (FacilityManager).
- Never hidden; included in board mode and screenshots. No pill only when no visible source is `SIMULATED` (`HW-REMOTE`/`HW-PHYSICAL` rows still carry their own badges).

## Devices wireframe (desktop)
```
Devices                                                  (h1)
Summary: 5 online · 1 offline · 5 SIMULATED · 1 HW-REMOTE · 0 HW-PHYSICAL
Filters: [Evidence: All ▾] [Connection: All ▾] [Search room/device]
┌──────────────┬────────┬────────────────┬─────────────┬────────────┬────────────┐
│ Device       │ Room   │ Evidence       │ Connection  │ Last seen  │ Health     │
├──────────────┼────────┼────────────────┼─────────────┼────────────┼────────────┤
│ sim-vega     │ Vega   │ [SIMULATED]    │ (●) Online  │ 4 s ago    │ (✓) OK     │
│ sim-orion    │ Orion  │ [SIMULATED]    │ (⊘) Offline │ 10:02      │ (?) Unknown│
│ e84-livelab  │ Lyra   │ HW-REMOTE      │ (●) Online  │ 2 s ago    │ (✓) OK     │
│ —            │ Atlas  │ Source unknown │ (?) No sensor│ never     │ (?) Unknown│
└──────────────┴────────┴────────────────┴─────────────┴────────────┴────────────┘
```
Row → detail drawer: identifiers (mono), last derived telemetry (occupancy state only — never raw audio/video), recent connect/disconnect events. Default sort: offline/unknown first. Mobile: rows become cards.

## Simulation panel (wireframe-level; depends on architect/iot contracts, US-007 scenarios)
```
Simulation                       Simulator: (●) Running · SIMULATED
Scenarios
  [Run] ghost-booking — no presence in Orion (ghost booking demo)
  [Run] Lyra becomes occupied
  [Run] device-offline Orion (shows Unknown)
  [Run] Reset
Event log (last 20) …
```
Run → confirm dialog with effect text → result toast + log entry. Disabled with reason when simulator unreachable.

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| mobile | Device cards |
| tablet / desktop | Table |
| board | Indicator pill only |

## States
| State | Behavior and copy |
|---|---|
| Loading | Table skeleton rows |
| Empty | "No devices registered yet." |
| Error | Alert + Retry |
| Disconnected / stale | Banner; "Last seen" keeps ageing; connection → Unknown after threshold |
| Unknown | Explicit "Unknown"/"never", never blank |
| Permission denied | Employee: route guarded, nav hidden; direct URL shows "FacilityManager access needed." |

## Accessibility (WCAG 2.2 AA)
- Real `<table>` with caption "Devices (6)", `th scope="col"`, sortable headers as buttons with `aria-sort`.
- Drawer as dialog with focus return; status cells icon + text; filters labelled.
- Evidence text never colour-only.

## Open questions
Device fields available (architect); whether simulator control goes through the backend (architect/security).
