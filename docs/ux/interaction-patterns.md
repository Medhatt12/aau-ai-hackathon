# Interaction patterns

Owner: ux-designer · Version 1 · Draft. Tokens/components: [design-system.md](design-system.md). Accessibility: [accessibility.md](accessibility.md).

## 1. Navigation and information architecture
| Route | Title (`document.title`) | Nav label | Roles |
|---|---|---|---|
| `/sign-in` | Sign in — SpacePulse | — | none (FEAT-001 US-002) |
| `/rooms` | Find a room — SpacePulse | Find a room | all |
| `/rooms/:roomId` (mobile booking: `/rooms/:roomId/book`) | Orion — SpacePulse | — | all |
| `/bookings` | My bookings — SpacePulse | My bookings | all |
| `/live` (`?mode=board`) | Live status — SpacePulse | Live | all |
| `/notifications` (bell panel on desktop) | Notifications — SpacePulse | bell "Notifications (2 new)" | all |
| `/admin/devices`, `/admin/simulation` | Devices / Simulation — SpacePulse | Admin | FacilityManager |
| later: `/insights`, `/eco-points`, `/match`, `/quiet-zones`, `/lost-found` | | | |

Shell: skip link "Skip to main content" → header (logo, nav, global SimulatedBadge when any simulated source contributes, EcoPointsChip (later), bell, user name + role menu incl. Sign out, theme toggle) → LiveConnectionBanner slot → `<main>` → toast region. Mobile: bottom nav with 4 items (Find, Bookings, Live, More), each ≥ 48 px tall, icon + text. Sign-in error copy: "Invalid sign-in" (US-002-AC2).

## 2. Room status derivation (display contract)
FEAT-003 models two dimensions per room: **booking status now** (`Free` / `Booked` / `Checked-in`) and **occupancy** (`Occupied` / `Vacant` / `Unknown`). Both are always shown as text (US-009-AC1). The tile's headline status (border colour, icon) is derived:

| Order | Condition | Headline |
|---|---|---|
| 1 | Occupancy Unknown (no sensor, offline, last valid message > 30 s) | **Unknown** + reason; booking status still shown as second line |
| 2 | Occupancy Occupied | **Occupied** |
| 3 | Booking started, not checked in, within check-in window | **Awaiting check-in** + "Releases 10:10" |
| 4 | Booking status Booked / Checked-in (room Vacant) | **Booked** / **Checked-in** |
| 5 | Occupancy Vacant and booking status Free | **Free** (+ "until 14:00") |

Never default to Free while loading, on error, or after disconnect. Availability for a **future** slot (calendar) is separate from the live status and stays bookable even if occupancy is Unknown. Other users' bookings show "Booked" without name or title (BR-009).

## 3. Real-time updates
- Visual updates throttled to ≤ 1 per tile per second; batch bursts.
- Status change → one-shot 1.2 s background highlight (reduced motion: static "Changed 10:12" marker for 10 s).
- Lists **never re-order** while the user is interacting; show "3 updates — Refresh order" instead. Board grids have fixed positions.
- "Pause live updates" control on `/live` (2.2.2); paused state shows "Paused at 10:12 — Resume".
- After reconnect: fetch a fresh snapshot before applying events; then "Live updates restored" (US-009-AC5).

## 4. Freshness, stale and disconnected
- Header shows "● Live · updated n s ago" (FreshnessLabel, text only, static dot).
- Per-room occupancy older than 30 s → Unknown (US-008-AC2).
- Connection lost ≥ 10 s → banner "Live updates paused" and values marked stale ("as of 10:02") until each turns Unknown.
- KPIs: stale treatment (label + time), never silently frozen.

## 5. Screen-reader live announcements
- One persistent, visually hidden `aria-live="polite"` region in the app shell, fed by a single announcer service.
- Coalesce: at most one announcement per 10 s; bursts summarised ("2 updates on your bookings").
- Announce only: own booking events (check-in confirmed, release warning, released), connection changes, status change of the room currently open in detail.
- Board: announcements **off** by default; toggle "Announce changes" → summary at most every 30 s.
- `role="alert"` only for failed user actions and "Live updates unavailable".
- Never announce telemetry ticks or freshness counters.

## 6. Provenance labelling
- Evidence badge on every room tile/card, device row, KPI and chart: `SIMULATED` / `HW-REMOTE` / `HW-PHYSICAL` / "Source unknown" (BR-018, US-009-AC6). No physical kit exists, so expect `HW-REMOTE` (Infineon Live Lab) at best; never relabel remote as physical. Global pill whenever any visible data is simulated. Board mode never hides it.
- Estimated: "≈" prefix + "Estimated" label + info button (method, baseline, assumptions); meaningful rounding.
- Demo settings visible where they change behaviour, e.g. "Grace 1 min (demo setting)" (US-011-AC7).

## 7. Forms and validation
- Validate on blur after the first edit and on submit; errors in text below the field; summary at top on submit with links to fields; focus summary heading.
- Use the product's exact messages: "Duration must be between 15 minutes and 4 hours", "Bookings are possible up to 14 days ahead", "You already have a booking at this time", "Room capacity is 6", "Room already booked" (FEAT-002).
- Never clear input on error; carry filters into the booking form (3.3.7).
- Booking is **not** optimistic: submitting state, then server result. Check-in/release: pending button state; update from server response.
- Times 24 h, 15-min steps only (BR-003).

## 8. Confirmation vs undo
| Action | Pattern |
|---|---|
| Create booking | No confirm dialog; clear confirmation + Cancel booking available |
| Cancel future booking | Confirm dialog ("Cancel booking", "Keep booking"); not offered once started (US-006-AC4) |
| Release room early | Confirm dialog (others may book immediately → undo unreliable) |
| Check in | Direct action, success toast; idempotent |
| Dismiss notification | Direct |
| Simulator scenario | Confirm dialog stating effect |

## 9. Notifications
Personal events produce a toast (if the app is open) + entry in the notification list (US-014, COULD). Ghost warnings persist until acted on or dismissed and include **Check in**. Countdown texts update once per minute ("Releases in 4 min"), last minute "Releases in less than 1 min". Browser push out of MVP scope.

## 10. Focus management
- Route change: focus the new view's `h1` (`tabindex="-1"`), update title.
- Dialog: focus inside; return to trigger on close.
- After booking success: focus confirmation heading. After release/check-in: focus the booking card's status text (`tabindex="-1"`).
- Removed focused element (e.g. dismissed toast): move focus to a logical neighbour, never `body`.
- Sticky header/banner: `scroll-padding-top` so focused items are never hidden (2.4.11).

## 11. Gamification tone (FEAT-006, later)
- Lead with gains: "+15 EcoPoints for releasing early — thanks for freeing the room."
- Deductions always show amount, reason with times, evidence summary ("No check-in and no presence detected 09:50–10:10"), **Appeal** (→ "Under review"), and how to avoid it next time.
- No public penalty rankings. No deduction when occupancy was Unknown (consistent with US-011-AC3).

## 12. Privacy-forward copy (glossary)
| Use | Avoid |
|---|---|
| Occupied / Vacant / presence detected | person seen, detected people, watched, tracked |
| sensor, device | camera, surveillance, monitoring of people |
| potential forgotten item | we saw your item, item found on camera |
| Booked (for others' bookings) | names or titles of other people's bookings |
| estimated | saved (as a measured fact) |
| SIMULATED | "demo data" without saying it is simulated |
