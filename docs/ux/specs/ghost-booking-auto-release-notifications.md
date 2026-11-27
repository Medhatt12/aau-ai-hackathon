# UX Spec — Ghost-booking warning and auto-release notifications

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 |
| Feature / Stories | [FEAT-004](../../product/features/FEAT-004-ghost-booking-auto-release.md) US-011 (display), US-014 (COULD — in-app notification) |
| Status | Draft |

## User journey
J2 in [journeys.md](../journeys.md).

## Surfaces
| Surface | When | Content |
|---|---|---|
| Booking card + board tile (MUST, part of US-011 display) | From start until check-in/release | Awaiting check-in + countdown "Releases 10:10" |
| Warning toast (persistent, warning) — US-014 / UXQ-01 | Before release (proposed 5 min; with 1-min demo grace: at start) | "Orion: check in by 10:10 or the room will be released for others." [Check in] [Dismiss] |
| Released toast (persistent, info) — US-014 | At auto-release | "Your booking for Orion (10:00–11:00) was released at 10:10 — no check-in and no presence detected. [Book again]" |
| Unconfirmed info | Occupancy Unknown at release time (US-011-AC3) | "We couldn't confirm whether Orion is in use, so it wasn't released. Please check in." — visible to booker and FacilityManager |
| Notification list entry | Every event above | Same text, timestamp, read/unread |
| Board change feed | At release | "10:10 Orion auto-released (no check-in)" — no person names (BR-009) |
| Deduction entry (FEAT-006, later) | After verified ghost booking | "−10 EcoPoints · Booking released after no check-in (09:50–10:10). Wrong? [Appeal]" |

## Wireframe — notification panel (desktop popover / mobile route)
```
Notifications                         [Mark all read]
● 10:05  Orion: check in by 10:10 or it will be released.
         [Check in to Orion]
  10:10  Orion released — no check-in, no presence. [Book again]
```

## Components
Toast/Alert, StatusBadge (awaiting_check_in, unknown), notification list (list of `article`s), bell button with text count.

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| mobile | Toasts top under header; notifications as full route |
| tablet / desktop | Toasts bottom-right; bell popover 400 px |
| board | Feed in right rail only (no toasts) |

## States
| State | Behavior and copy |
|---|---|
| Loading | 3 skeleton rows |
| Empty | "You're all caught up." |
| Error | "Couldn't load notifications. Try again." |
| Disconnected | Banner; list "As of 10:02"; the booking card countdown remains the reliable surface |
| Unknown sensor state | Unconfirmed info as above; never "released" |
| Action failed | Inline error in toast/entry: "Check-in failed. Try again." (`role="alert"`) |

## Accessibility (WCAG 2.2 AA)
- Keyboard flow: bell button "Notifications, 1 new" → list → actions.
- Focus management: toasts never steal focus; actions reachable via bell and booking card.
- Screen reader announcements: warning announced once (polite — not an error); release result once.
- Contrast / non-color indicators: unread marked by text "New" + dot; badge count as text.
- Reduced motion: toasts appear without slide.
- Timing: warning toasts never auto-dismiss (2.2.1).

## Motion
Toast enter 200 ms fade/slide (fade only under reduced motion).

## Open questions
UXQ-01 warning lead time and whether US-014 is in the MVP slice.
