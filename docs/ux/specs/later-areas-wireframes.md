# UX — Wireframe-level specs for later capability areas

Owner: ux-designer · Version 1 · Status: Draft, concept level. Each needs a full spec (states matrix, copy, AC traceability) before its iteration. FEAT IDs per [backlog](../../product/backlog.md) once assigned (EcoPoints referenced as FEAT-006 in FEAT-004).

## Sustainability dashboard (`/insights`)
Audience: sustainability lead. Questions: How much bookable time was recovered by auto/early release? What is the no-show rate? How much energy is estimated saved by Eco mode? Which rooms have no data?
```
Insights   [This week ▾] [Building A ▾]                 Updated 10:00 (hourly)
┌ Recovered room-hours ┐┌ No-show rate ┐┌ ≈ Energy saved  ESTIMATED ⓘ ┐┌ Coverage ┐
│ 42 h  +8 vs last wk  ││ 9 %  −3 pts  ││ ≈ 120 kWh  (range 90–150)   ││ 5/6      │
└──────────────────────┘└──────────────┘└─────────────────────────────┘└──────────┘
No-show rate by day (line, % axis, direct labels) | Rooms by Eco-mode hours (sorted bar)
[Show as table]
```
Rules: KPI definitions per the dashboard-design KPI template; baselines/targets `[NEEDS DECISION]` (UXQ-09); "Estimated" + method popover; SIMULATED label when inputs are simulated; no ever-growing "total CO₂" counter.

## EcoPoints (`/eco-points`)
```
EcoPoints  120      Booking reliability: 95 % (19 of 20 bookings used or released)
How to earn: Release early · Check in on time      How deductions work ⓘ
History
 +15  Released Vega early · Tue 10:35
 −10  Orion released after no check-in (09:50–10:10) · [Appeal] · Under review
```
Positive framing first; deductions with reason, evidence summary, appeal state (Submitted / Under review / Upheld / Reversed). No public penalty rankings; never a deduction for Unknown occupancy.

## Smart Room Match (`/match`)
```
What do you need?  [People 4] [Today 14:00, 1 h] [Needs: screen, quiet]
Best match: Lyra   (✓) Free 14:00–15:00
Why: fits 8 (you need 4) · has screen · quiet now (low noise band)
[ Book Lyra ]    Other good options: Vega (no screen), Atlas (Unknown live status)
```
Explanations as plain bullet reasons; Unknown sensor data lowers rank and is stated, never hidden.

## Live Quiet Zones (`/quiet-zones`)
```
Quiet spaces now                          Updated 8 s ago
 Library alcove   Quiet      (noise band: low)        [SIMULATED]
 Vega             Moderate
 Lounge           Unknown — no recent data
```
Noise shown as derived bands (Quiet / Moderate / Busy / Unknown) with icon + text; copy: "Measured as a sound-level band on the device; no audio is recorded or sent." No "listening" wording.

## Lost & Found (`/lost-found`)
```
Potential forgotten item — Orion, after your booking 10:00–11:00
Detected 11:02 by the room sensor (no images stored)      [SIMULATED]
[ It's mine — I'll pick it up ]  [ Not mine ]  [ Nothing was left ]
```
Wording "Potential forgotten item"; never show or imply images of people; facility view lists open items by room with age.
