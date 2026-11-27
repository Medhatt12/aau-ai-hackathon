# UX Spec — Room discovery, availability and booking

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 |
| Feature / Stories | [FEAT-002](../../product/features/FEAT-002-room-booking.md) — US-003, US-004, US-005 (live status display from FEAT-003) |
| Status | Draft |

## User journey
J1 in [journeys.md](../journeys.md).

## Screens
| Screen | Purpose | Route | Primary action |
|---|---|---|---|
| Find a room | Search rooms by time and needs, see live status and slot availability (US-003) | `/rooms` | Book room |
| Room detail + booking | Room facts, day timeline, booking form (US-004) | `/rooms/:roomId` (desktop side panel), `/rooms/:roomId/book` (mobile full screen) | Book room |
| Booking confirmation | Confirm and set expectations | same route, confirmation state | View my bookings |

## Wireframes
Mobile (360 px)
```
┌────────────────────────────────┐
│ SpacePulse  [SIMULATION]  Emma ≡│ header
│ ⚠ Live updates paused · 10:02   │ LiveConnectionBanner (only if not connected)
├────────────────────────────────┤
│ Find a room                (h1) │
│ Date [Tue 3 Dec ▾]              │
│ Start [10:30 ▾]  Length (•1h)   │
│ People [4 ▾]   [Filters (2)]    │
│ 2 rooms available · Updated 5 s │ result count (polite, on filter change)
├────────────────────────────────┤
│ Vega                 [SIMULATED]│ name = link; evidence badge
│ Building A · Floor 2 · 6 seats  │
│ (✓) Free · until 12:00          │ StatusBadge (now)
│ Available 10:30–11:30           │ slot availability
│ Screen · Whiteboard             │
│ [         Book Vega          ]  │ 48 px button
├────────────────────────────────┤
│ Lyra                 [SIMULATED]│
│ (?) Unknown · No data since 9:58│ dashed badge
│ Available 10:30–11:30           │ future slot still bookable
│ [         Book Lyra          ]  │
└────────────────────────────────┘
 [Find] [Bookings] [Live] [More]    bottom nav
```
Desktop (≥ 1024 px): filter bar across top; results list left (7/12 columns); selected room detail + BookingForm + TimeSlotPicker right (5/12), sticky.
```
┌ Find a room ───────────────────────────────────────────────────────────┐
│ [Date][Start][Length][People][Equipment][Floor]       2 available · 5 s │
├───────────────────────────────────────────┬────────────────────────────┤
│ RoomCard Vega (selected)                  │ Vega  [SIMULATED]          │
│ RoomCard Lyra                             │ (✓) Free · until 12:00     │
│ RoomCard Orion  Not available · View times│ Occupancy: Vacant · 5 s    │
│ …                                         │ Tue 3 Dec  ‹ ›             │
│                                           │ 10:00 Booked               │
│                                           │ 10:30 [Selected ✓]         │
│                                           │ 11:00 [Selected ✓]         │
│                                           │ Start [10:30] Length (•1h) │
│                                           │ Title [           ]        │
│                                           │ [ Book room ]  Cancel      │
└───────────────────────────────────────────┴────────────────────────────┘
```
Confirmation:
```
(✓) Booked — Vega                 (h2, focused)
Tue 3 Dec, 10:30–11:30 · Building A, Floor 2
Check in between 10:20 and 10:40. If nobody checks in and no presence
is detected, the room is released at 10:40 so others can use it.
[ View my bookings ]   Book another room
```

## Components
| Component | Variants | States | Notes |
|---|---|---|---|
| RoomCard | compact / list / selected | loading, default, unavailable-for-slot, live unknown | [design-system.md](../design-system.md) |
| StatusBadge | 5 statuses | changed | live status "now" |
| SimulatedBadge | chip | — | evidence per room |
| BookingForm, TimeSlotPicker | — | all form states | prefilled from filters; 15-min steps only |
| EmptyState, Skeleton, Toast | — | — | |

## Visual hierarchy and copy
Order of attention: room name → status → slot availability → Book. Copy: "Available 10:30–11:30", "Not available — booked 10:00–11:00" + "View times" (no name/title — BR-009, US-003-AC6), count "2 rooms available for 10:30–11:30".
Errors (exact, FEAT-002): "Room already booked" + "Pick another time or room." with buttons for the 3 nearest free slots and link "See other rooms for 10:30–11:30"; "Duration must be between 15 minutes and 4 hours"; "Bookings are possible up to 14 days ahead"; "You already have a booking at this time"; "Room capacity is 6"; search with end ≤ start: "End time must be after start time" (US-003-AC3 names the violated limit).

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| mobile | Stacked filters (collapsible "Filters (n)"), card list; detail/booking full-screen route; sticky bottom primary button |
| tablet | 2-column card grid; booking full-screen |
| desktop | List + sticky detail panel (`aria-current` on selected card) |
| room display / kiosk | Not in MVP (UXQ-06) |

## States
| State | Behavior and copy |
|---|---|
| Loading | 3 RoomCard skeletons; "Loading rooms…" (visually hidden) |
| Empty | "No rooms are free for 10:30–11:30 with these filters." → **Clear filters**; "Next free: 11:30–12:30 (2 rooms)" if available |
| Error | Alert "We couldn't load rooms. Check your connection and try again." **Try again**; filters kept |
| Disconnected / stale real-time data | Banner; live statuses age into Unknown; slot availability shows "Availability checked 10:02 · Refresh" |
| Unknown sensor state | StatusBadge Unknown with reason ("No sensor" / "No data since …"); future-slot booking allowed; for the current slot hint "Live status unknown — the room may be in use." |
| Permission denied | "You can't book this room." + reason from server |

## Accessibility (WCAG 2.2 AA)
- Keyboard flow: filters → result count → cards (name link, Book button) → detail panel. Book opens panel/route and moves focus to its `h2`.
- Focus management: result count change doesn't move focus; after success focus confirmation heading; after error focus error summary.
- Screen reader announcements: only the debounced (1 s) result count; card status changes not announced unless the room is open in detail.
- Contrast / non-color indicators: status icon + label; "Not available" as text, not greyed out.
- Reduced motion: no slide-in panel; instant.

## Motion
Panel fade 200 ms; status change highlight per design system.

## AC traceability
| AC | Where |
|---|---|
| US-003-AC1/AC2/AC4 | Find a room results, capacity filter |
| US-003-AC3 | Search validation message |
| US-003-AC6 | TimeSlotPicker booked slots without names |
| US-004-AC1 | BookingForm success → confirmation, My bookings |
| US-004-AC2..AC7 | BookingForm validation copy; 15-min selects |
| US-005-AC1/AC2 | Conflict state |
| US-003-AC5, US-004-AC8, US-005-AC3/AC4 | Non-UI (performance, persistence, API) |

## Open questions
UXQ-04 (bookable hours of day).
