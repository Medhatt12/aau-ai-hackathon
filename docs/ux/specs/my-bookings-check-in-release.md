# UX Spec — My bookings, check-in and early release

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 |
| Feature / Stories | [FEAT-002](../../product/features/FEAT-002-room-booking.md) US-006; [FEAT-004](../../product/features/FEAT-004-ghost-booking-auto-release.md) US-011 (display), US-012, US-013 |
| Status | Draft |

## User journey
J2 and J3 in [journeys.md](../journeys.md).

## Screens
| Screen | Purpose | Route | Primary action |
|---|---|---|---|
| My bookings | See upcoming/active/past bookings (last 7 days) and act on them | `/bookings` | Context-dependent: Check in / Release room early |
| Booking detail (optional) | Full history incl. release reason | `/bookings/:id` | — |

## Wireframe (mobile; desktop is the same list centred, max 768 px)
```
My bookings                                   (h1)
[ Upcoming (3) ] [ Past ]                     two filter links

NOW ──────────────────────────────────────────
┌──────────────────────────────────────────┐
│ Orion · 10:00–11:00          [SIMULATED] │
│ (⧗) Awaiting check-in · Releases 10:10   │  amber StatusBadge
│ Releases in 4 min if nobody checks in    │
│ [      Check in to Orion      ]          │  primary
└──────────────────────────────────────────┘
┌──────────────────────────────────────────┐
│ Vega · 09:00–12:00                       │
│ (✓) Checked-in · until 12:00             │
│ [ Release Vega early ]                   │
└──────────────────────────────────────────┘
LATER ────────────────────────────────────────
│ Lyra · 14:00–15:00 · Confirmed · Check-in opens 13:50 │ [Cancel booking]
PAST (filter) ────────────────────────────────
│ Atlas · Released-Early 10:35                                  │
│ Orion · Auto-Released 10:10 — no check-in and no presence 09:50–10:10 │
│ Orion · Unconfirmed — sensor unknown (not released)           │
```

## Booking card states (FEAT-002 US-006-AC1 statuses)
| Status | Status line | Actions |
|---|---|---|
| Confirmed, before window | "Confirmed · Check-in opens 09:50" | Cancel booking |
| Confirmed, window open, before start | "Check in now — releases 10:10 if unused" | **Check in**, Cancel booking |
| Confirmed, after start (awaiting check-in) | Awaiting check-in · "Releases in n min" | **Check in** (cancel not offered — US-006-AC4) |
| Confirmed + flag "Unconfirmed — sensor unknown" | "Unconfirmed — sensor unknown. Not released; please check in." | **Check in** |
| CheckedIn | "Checked-in · until 11:00" (manual or "via presence") | **Release room early** |
| Released-Early | "Released early 10:32" (+ "Eligible for EcoPoints" if UXQ-03 confirmed) | — |
| Auto-Released | "Auto-released 10:10 — no check-in and no presence detected 09:50–10:10" | Book again |
| Cancelled / Completed | text only (+ cancellation reason if set by FacilityManager) | Book again |

Demo grace setting shown in booking details: "Check-in grace: 1 min (demo setting)" (US-011-AC7).

## Dialogs
Release early — title "Release Orion now?" Body: "Your booking ends now and the rest of the time becomes available to others." Buttons: **Release room** · Keep booking. Errors inside dialog: "Couldn't release the room. Your booking is unchanged. Try again." Not checked in / already ended: "This booking can't be released early: [reason]."
Cancel — title "Cancel booking for Lyra, 14:00–15:00?" Buttons: **Cancel booking** (danger) · Keep booking.

## Copy
Check-in success: "Checked in to Orion — enjoy your meeting." Release success: "Orion released — thanks for freeing it up." Check-in rejected (US-012-AC2): "Check-in opens at 09:50" / "Booking was released". Others' booking actions → 403: "You can only change your own bookings."

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| mobile | Single column; actions full-width, 48 px |
| tablet | Centered list 768 px; actions inline right |
| desktop | Same as tablet |
| room display / kiosk | n/a |

## States
| State | Behavior and copy |
|---|---|
| Loading | 2 card skeletons |
| Empty | "You have no upcoming bookings." → **Find a room** |
| Error | Alert + Try again; cached cards stay with "As of 10:02" |
| Disconnected / stale | Banner; countdowns continue from server-time offset with "Status may be out of date"; actions still call the server and report the result |
| Unknown sensor state | "Unconfirmed — sensor unknown" flag as above |

## Accessibility (WCAG 2.2 AA)
- Keyboard flow: filter links → cards in time order → card actions.
- Focus management: after check-in/release/cancel focus the card's status line (`tabindex="-1"`); dialog focus returns to the trigger.
- Screen reader announcements: countdown text updates per minute and is **not** live; the release warning and the release result are announced once via the global region.
- Contrast / non-color indicators: status icon + text; buttons include the room name.
- Reduced motion: status line change without fade.

## Motion
Status line change: 200 ms fade; none under reduced motion.

## AC traceability
US-006-AC1 (status list), US-006-AC2/AC4 (cancel rules), US-011-AC3/AC7 (flag, demo grace), US-012-AC1..AC5 (check-in states/messages), US-013-AC1..AC4 (release dialog/states).

## Open questions
UXQ-01 (warning lead time), UXQ-03 (show reward eligibility before FEAT-006?).
