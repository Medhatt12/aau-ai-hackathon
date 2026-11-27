# SpacePulse — Domain Model

| Field | Value |
|---|---|
| Owner | architect (data details with database-engineer) |
| Status | PROPOSED (INIT-T02) |
| Version | 1 (2026-11-27) |
| Rules | [business-rules.md](../product/business-rules.md) |

## 1. Glossary (ubiquitous language)

| Term | Meaning | Module |
|---|---|---|
| Organization | The single tenant (BR-001); `OrganizationId` seam only | Identity/Rooms |
| Room | Bookable space with capacity and equipment | Rooms |
| Slot | 15-min aligned interval `[t, t+15m)` in UTC | Bookings |
| Booking | Reservation of a room by a user for `[startUtc, endUtc)` | Bookings |
| Active booking | Status `Confirmed` or `CheckedIn` | Bookings |
| Slot claim | Row reserving one slot for a room (and for a user) while a booking is active | Bookings |
| Check-in window | `[max(start−lead, createdAt), graceExpiry]`, grace expiry = `max(start, createdAt) + grace` (BR-011) | Bookings |
| Ghost booking | Active booking without check-in at grace expiry; **Verified** or **Unverified** (BR-012) | Bookings |
| Effective end | `endUtc`, or release/cancel time for terminated bookings | Bookings |
| Occupancy state | `Occupied`, `Vacant`, `Unknown` (+ reason `NoSensor`/`Stale`/`DeviceOffline`) per room | Occupancy |
| Known coverage | Share of a window during which the room's state was not `Unknown` | Occupancy |
| Evidence class | `SIMULATED`, `HW-PHYSICAL`, `HW-REMOTE` (BR-018) from the device registry | DeviceIntegration/Occupancy |
| Device | Registered MQTT identity assigned to ≤ 1 room | DeviceIntegration |
| EcoPoints ledger | Append-only entries per user (+5, +10, −15, compensations) | Rewards |
| Appeal | User objection to a penalty, decided by a FacilityManager | Rewards |
| Room mode | `Comfort` / `Eco` indicator; command state `Pending/Acknowledged/Unconfirmed` | Energy |

## 2. Aggregates and invariants

| Aggregate (module) | Key fields | Invariants |
|---|---|---|
| **User** (Identity) | Id, OrganizationId, Email, DisplayName, Role, PasswordHash | Role ∈ {Employee, FacilityManager}; email unique |
| **Room** (Rooms) | Id, OrganizationId, Name, Capacity, Equipment[], PowerDeltaKw | Capacity ≥ 1; name unique |
| **Booking** (Bookings) | Id, RoomId, UserId, Title, Attendees, StartUtc, EndUtc, CreatedAtUtc, Status, CheckIn{AtUtc, Method}, Ghost{Classification, EvaluatedAtUtc}, EffectiveEndUtc, CancelReason, CancelledBy, ReleaseRewardEligible | I1 start/end on 15-min boundaries; I2 15 min ≤ duration ≤ 4 h; I3 start ≥ current slot start and ≤ now+14 d (at creation); I4 1 ≤ attendees ≤ room capacity; I5 **no two active bookings of a room share a slot** (DB UNIQUE, ADR-0004); I6 **no two active bookings of a user share a slot** (DB UNIQUE); I7 ≤ 5 active future bookings per user; I8 claims exist iff active; I9 status transitions only per §3; I10 check-in recorded at most once |
| **RoomOccupancy** (Occupancy) | RoomId, State, Reason, SourceClass, LastObservedAtUtc, LastReceivedAtUtc, Sequence | Stale > 30 s ⇒ `Unknown`; no device ⇒ `Unknown(NoSensor)`; Sequence strictly increasing |
| **OccupancyEvent** (Occupancy) | RoomId, DeviceId, State, SourceClass, ObservedAtUtc, ReceivedAtUtc | Append-only; deleted after 7 days (BR-017) |
| **Device** (DeviceIntegration) | DeviceId, RoomId?, SourceClass, Enabled, LastAcceptedObservedAtUtc, FaultWindows[] | One room per device; one active device per room (MVP) |
| **EcoPointsAccount** (Rewards) | UserId, Entries[] {Id, BookingId, RuleId, Points, AtUtc, CompensatesEntryId?} | Append-only; unique (BookingId, RuleId) for awards/penalties; daily reward cap 30; ≤ 1 penalty/day; balance ≥ 0 (penalty clipped) |
| **Appeal** (Rewards) | Id, PenaltyEntryId, UserId, Reason(≤500), Status, DecidedBy, DecidedAtUtc | Filed ≤ 7 d after penalty; one per penalty; decided once |
| **RoomEnergyMode** (Energy) | RoomId, Mode, CommandState, LastEcoSwitchAtUtc, VacantSinceUtc | Eco only if Vacant ≥ 10 min known and no booking within 15 min; Eco switches ≥ 5 min apart; Unknown ⇒ Comfort |

All timer values come from options `SpacePulse:Timers` (grace, checkInLead, staleThreshold, ecoVacantMinutes, ecoLookahead, ecoMinSwitchInterval, ackTimeout) — BR-014.

## 3. Booking state machine

```mermaid
stateDiagram-v2
  [*] --> Confirmed: create (claims inserted)
  Confirmed --> Cancelled: cancel before start (owner / FM+reason)
  Confirmed --> CheckedIn: manual check-in in window
  Confirmed --> CheckedIn: Occupied (receivedAt) in window
  Confirmed --> AutoReleased: grace expiry ∧ Verified ghost
  Confirmed --> Confirmed: grace expiry ∧ Unverified → flag "Unconfirmed — sensor unknown"
  Confirmed --> Completed: end reached (incl. Unconfirmed)
  CheckedIn --> ReleasedEarly: release before end (owner / FM)
  CheckedIn --> Completed: end reached
  Cancelled --> [*]
  AutoReleased --> [*]
  ReleasedEarly --> [*]
  Completed --> [*]
```

| Transition | Guard | Effects |
|---|---|---|
| → Cancelled | now < start; owner or FM (reason required for FM) | Delete claims; `BookingCancelled` |
| → CheckedIn | now (or occupancy receivedAt) ∈ window; idempotent | `BookingCheckedIn{method}` |
| → AutoReleased | evaluator: coverage ≥ 80 %, never Occupied in window, Vacant at grace expiry | EffectiveEnd = now; delete claims; `GhostBookingVerified`, `BookingAutoReleased` |
| Unconfirmed flag | evaluator: otherwise (not Occupied in window) | `GhostBookingUnverified` (no penalty) |
| → ReleasedEarly | status CheckedIn; now < end | EffectiveEnd = now; eligibility = (end−now ≥ 15 min ∧ now−checkIn ≥ 10 min); delete claims; `BookingReleasedEarly` |
| → Completed | evaluator: end ≤ now | `BookingCompleted` |

Evaluator decision at grace expiry (Bookings, using `IOccupancyHistory.GetWindowSummary(roomId, from, to)` → `{coverage, everOccupied, stateAtEnd}`): if `everOccupied` → CheckedIn(presence, catch-up for lost events); else if Verified → AutoReleased; else Unconfirmed. All updates are conditional on `Status='Confirmed'`.

## 4. Room occupancy state machine

```mermaid
stateDiagram-v2
  [*] --> Unknown_NoSensor: room without device
  Unknown_NoSensor --> Unknown_Stale: device assigned
  [*] --> Unknown_Stale: startup (no fresh data)
  Unknown_Stale --> Occupied: valid telemetry Occupied
  Unknown_Stale --> Vacant: valid telemetry Vacant
  Occupied --> Vacant: valid telemetry Vacant
  Vacant --> Occupied: valid telemetry Occupied
  Occupied --> Unknown_Stale: no valid telemetry > 30 s
  Vacant --> Unknown_Stale: no valid telemetry > 30 s
  Occupied --> Unknown_DeviceOffline: status offline / LWT
  Vacant --> Unknown_DeviceOffline: status offline / LWT
  Unknown_DeviceOffline --> Occupied: valid telemetry
  Unknown_DeviceOffline --> Vacant: valid telemetry
```

Known-coverage computation: each accepted event covers `[receivedAt, min(nextReceivedAt, receivedAt + staleThreshold, offlineAt))`; coverage = covered ∩ window / window length.

## 5. Energy mode (summary)

```mermaid
stateDiagram-v2
  [*] --> Comfort
  Comfort --> Eco: Vacant ≥ 10 min ∧ no booking ≤ 15 min ∧ last Eco switch ≥ 5 min ago
  Eco --> Comfort: Occupied ∨ Unknown ∨ booking starts ≤ 15 min
```
Each mode change issues a command: `Pending` → `Acknowledged` (ack ≤ 5 s) or retry ×2 → `Unconfirmed` (BR-025).

## 6. Domain / integration events

| Event (integration, in-process) | Publisher | Consumers | Key payload |
|---|---|---|---|
| `RoomOccupancyChanged` | Occupancy | Bookings (presence check-in), Energy, Realtime | roomId, state, reason, sourceClass, receivedAtUtc, sequence |
| `BookingCreated` | Bookings | Energy, Realtime | bookingId, roomId, start, end |
| `BookingCancelled` | Bookings | Energy, Realtime | bookingId, roomId, byRole |
| `BookingCheckedIn` | Bookings | Rewards (+5), Realtime | bookingId, userId, method, atUtc |
| `GhostBookingVerified` | Bookings | Rewards (−15) | bookingId, userId, roomId, window |
| `GhostBookingUnverified` | Bookings | Realtime | bookingId, roomId |
| `BookingAutoReleased` | Bookings | Energy, Realtime | bookingId, roomId, effectiveEnd |
| `BookingReleasedEarly` | Bookings | Rewards (+10 if eligible), Energy, Realtime | bookingId, userId, eligible |
| `BookingCompleted` | Bookings | Rewards (reliability), Realtime | bookingId |
| `DeviceFaultMarked` | DeviceIntegration | Rewards (auto-reverse penalty, BR-021) | deviceId, roomId, fromUtc, toUtc |
| `ModeCommandAcknowledged` / `ModeCommandTimedOut` | DeviceIntegration | Energy | roomId, commandId |
| `RoomModeChanged` | Energy | Realtime | roomId, mode, commandState |
| `PenaltyAppealDecided` | Rewards | Realtime (user group) | appealId, outcome |

Device offline is **not** an event: DeviceIntegration calls `IOccupancyIngestion.MarkDeviceOffline(roomId)` (avoids an Occupancy→DeviceIntegration cycle). Appeal *Upheld* calls `IBookingGhostCommands.MarkOverturned(bookingId)` in Bookings.Contracts. A consumer of an event references the publisher's `Contracts` — this is consistent with the dependency arrows in [overview §3](overview.md#3-backend-modules-c4-level-3).

Events are dispatched after commit; handlers are idempotent (unique keys or conditional updates). Correctness-critical outcomes are recomputed by pollers (overview rule D7).
