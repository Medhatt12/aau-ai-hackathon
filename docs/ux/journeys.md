# Journeys and task flows (MVP)

Owner: ux-designer · Version 1 · Draft. Personas below are **working personas** for UX; the product-owner owns the official personas (Emma/Ben = Employee, Felix = FacilityManager in FEAT-001..004).

| Persona | Context | Goal | Success signal |
|---|---|---|---|
| **Booker** (Emma/Ben, employee/student) | Phone between classes or laptop at desk; low attention, time pressure | Get a suitable room quickly; avoid surprises | Booked in < 60 s; knows check-in rule |
| **Facility / sustainability lead** (Felix) | Desktop or wall screen; monitoring | See utilisation, ghost bookings, estimated savings | Trusts the numbers (freshness, provenance) |
| **Operator / admin** | Desktop | Keep devices healthy; run the demo simulator | Sees offline/simulated devices at a glance |
| **Judge / demo audience** | Projector at 1920×1080, 3–6 m away | Understand the value in 30 s | Sees a room go Awaiting check-in → Free live, labelled SIMULATED |

Check-in window 10 min before to 10 min after start (FEAT-004; demo grace may be 1 min). Warning lead time is a UX proposal (UXQ-01).

## J1 — Find and book a room (FEAT-002)
```mermaid
journey
  title Booker reserves a room for a team meeting
  section Find
    Open SpacePulse on phone: 4: Booker
    Set day, start, duration and team size: 4: Booker
    Compare rooms by status, seats and equipment: 5: Booker
  section Book
    Confirm booking: 5: Booker
    Recover from a conflict if someone was faster: 2: Booker
  section Prepare
    Read check-in rule on confirmation: 4: Booker
```
```mermaid
flowchart TD
  A["Open Find a room"] --> B["Set date, start, duration, people, filters"]
  B --> C{"Any room available for the slot?"}
  C -->|No| C1["Empty state: try nearby times / clear filters"] --> B
  C -->|Yes| D["RoomCards: live status, slot availability, equipment, SIMULATED label"]
  D --> E["Book room"]
  E --> F["BookingForm prefilled; TimeSlotPicker shows the day"]
  F --> G{"Client validation OK?"}
  G -->|No| G1["Inline errors; focus error summary; input kept"] --> F
  G -->|Yes| H["Submit"]
  H --> I{"Server result"}
  I -->|Created| J["Confirmation: room, time, check-in window, auto-release rule"]
  I -->|Conflict| K["Room already booked: nearest free slots + other rooms"] --> F
  I -->|Network or server error| L["Error alert; input kept; Try again"] --> H
  I -->|Forbidden| M["You cannot book this room; reason"]
  J --> N["My bookings"]
```

## J2 — Check-in or no-show → auto-release (FEAT-004)
```mermaid
flowchart TD
  S["Confirmed booking"] --> W["Check-in opens 10 min before start"]
  W --> Q{"Checked in manually or presence in window?"}
  Q -->|Yes| OK["CheckedIn; never auto-released"]
  Q -->|"No, start passed"| G["Awaiting check-in; countdown on booking card and board"]
  G --> N["Warning before release: toast + notification (UXQ-01)"]
  N --> R{"Booker action"}
  R -->|Check in| OK
  R -->|No action| X{"Occupancy at release time"}
  X -->|"Known Vacant"| AR["Auto-Released; room becomes Free; verified ghost booking"]
  X -->|"Occupied in window"| OK
  X -->|"Unknown"| U["Not released; flag Unconfirmed - sensor unknown"]
  AR --> NT["Notification: released at 10:10, no check-in and no presence 09:50-10:10; Book again"]
  NT --> PEN["EcoPoints deduction later (FEAT-006) with reason and Appeal"]
```

## J3 — Early release (FEAT-004 US-013; EcoPoints later)
```mermaid
flowchart TD
  A["My bookings: CheckedIn booking"] --> B["Release room early"]
  B --> C["Dialog: release now, remaining time becomes bookable"]
  C -->|Keep booking| A
  C -->|Release room| D["Submit, button shows Releasing"]
  D --> E{"Result"}
  E -->|OK| F["Released-Early; toast; eligibility for EcoPoints shown if confirmed"]
  E -->|"Already ended or not checked in"| G["Info with reason"]
  E -->|Error| H["Error in dialog; booking unchanged; Try again"]
  F --> I["Board: booking Free; occupancy shown separately"]
```

## J4 — Live status board (FEAT-003)
```mermaid
flowchart TD
  A["Open Live, optional board mode"] --> B["Skeleton while snapshot loads"]
  B --> C["Summary counts + coverage + floor grids + recent changes"]
  C --> D["SignalR updates, max 1 visual update per tile per second"]
  D --> E{"Connection"}
  E -->|Connected| C
  E -->|"Lost for 10 s"| F["Banner Live updates paused; values marked stale"]
  F --> T{"Reading older than 30 s?"}
  T -->|No| F
  T -->|Yes| H["Occupancy becomes Unknown, never Free"]
  F -->|Restored| I["Resync snapshot; Live updates restored"] --> C
  C --> J["Select tile: room drawer with booking status, occupancy, evidence, freshness"]
  C --> K["Demo: simulator scenario runs; tile highlights once"]
```

## Journey → screen map
| Journey | Screens/specs |
|---|---|
| J1 | [room-discovery-and-booking](specs/room-discovery-and-booking.md) |
| J2 | [my-bookings-check-in-release](specs/my-bookings-check-in-release.md), [ghost-booking-auto-release-notifications](specs/ghost-booking-auto-release-notifications.md), [live-status-board](specs/live-status-board.md) |
| J3 | [my-bookings-check-in-release](specs/my-bookings-check-in-release.md), EcoPoints in [later-areas-wireframes](specs/later-areas-wireframes.md) |
| J4 | [live-status-board](specs/live-status-board.md), [admin-device-health-and-simulation](specs/admin-device-health-and-simulation.md) |
