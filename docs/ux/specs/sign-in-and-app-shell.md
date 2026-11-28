# UX Spec — Sign-in, app shell, room overview (minimal), devices (minimal)

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1.2 (2026-11-28, documentation only: compact SimulationPill, UXR-FEAT-001-c2 UX-09); 1.1 (2026-11-28, UXR-FEAT-001-c1 UX-01…UX-06); v1: ITER-00-UX1, 2026-11-27 |
| Stories | [FEAT-001](../../product/features/FEAT-001-foundation-demo-access.md) `US-002` (AC1–AC5), `US-001-AC3` (simulated last-seen); BR-018 evidence labelling; precursor of FEAT-002 `US-003` and FEAT-003 `US-010` |
| Status | Ready for implementation (ITER-00) |
| Builds on | [design-system.md](../design-system.md) v1.1, [interaction-patterns.md](../interaction-patterns.md), [accessibility.md](../accessibility.md) |

Scope rule: this spec defines **only** what ITER-00 ships. Anything not listed (filters, live room status, booking, notifications, theme toggle, bell, EcoPoints, bottom nav) is out of scope and must not be stubbed with placeholder UI.

## User journey
```mermaid
flowchart LR
  A[Any route, no session] --> S[/sign-in/]
  S -- valid --> R[/rooms/ name + role in header]
  S -- "Invalid sign-in" --> S
  S -- 429 --> S
  R -- Felix --> D[/admin/devices/]
  R -- Emma types /admin/devices --> N[Not permitted]
  R -- Sign out --> S2[/sign-in/ "You have signed out."]
  R -- any API 401 --> S3[/sign-in/ "Your session has ended…"]
```

## Screens and routes
| Route | `document.title` | Guard | Primary action |
|---|---|---|---|
| `/sign-in` | Sign in — SpacePulse | none; signed-in user → redirect `/rooms` | Sign in |
| `/` | — | redirect → `/rooms` (or `/sign-in` without session) | — |
| `/rooms` | Rooms — SpacePulse | session | read list |
| `/admin/devices` | Devices — SpacePulse | session + role `FacilityManager`; else **Not permitted** view (same URL, no redirect) | read list |
| `**` | Page not found — SpacePulse | session | link "Go to rooms" |

- Unauthenticated access to a guarded route → `/sign-in?returnUrl=<path>`; after success go to `returnUrl` if it is an internal path the role may open, else `/rooms`.
- ITER-00 nav label for `/rooms` is **Rooms** (becomes "Find a room" with US-003; that is a planned new version, not a silent change).

## Wireframes
### Sign-in (desktop; mobile identical, card full width with 16 px margin)
```
┌──────────────────────────────────────────────────────────────┐
│ SpacePulse                                                    │  minimal header (no nav, no user)
├──────────────────────────────────────────────────────────────┤
│ [ApiConnectionBanner slot]                                    │
│              ┌──────────────────────────────┐                 │
│              │ Sign in to SpacePulse   (h1) │                 │
│              │ Use your demo account.       │                 │
│              │ ┌ ⓘ notice (session/sign-out)┐│                │
│              │ ┌ ⚠ error summary ──────────┐│                 │
│              │ Email                         │                 │
│              │ [_____________________________]│                │
│              │ Password                      │                 │
│              │ [_______________________][Show]│                │
│              │ [        Sign in        ]     │  primary lg 48  │
│              └──────────────────────────────┘ max-w 400 px    │
└──────────────────────────────────────────────────────────────┘
```

### App shell + Rooms (desktop ≥ lg)
```
[Skip to main content]
┌───────────────────────────────────────────────────────────────────────────┐
│ SpacePulse   Rooms   Devices*        [Simulation active]**  Emma · Employee  [⏻ Sign out] │
├───────────────────────────────────────────────────────────────────────────┤
│ [ApiConnectionBanner slot — sticky under header]                           │
├───────────────────────────────────────────────────────────────────────────┤
│ Rooms (h1)                                                                 │
│ 7 rooms                                                                    │
│ ┌ Orion (h2) ────────┐ ┌ Vega ──────────────┐ ┌ Lyra ──────────────┐       │
│ │ 👥 Capacity 6       │ │ 👥 Capacity 4       │ │ 👥 Capacity 10      │       │
│ │ Display · Whiteboard│ │ No equipment listed │ │ Display · Video conf│       │
│ └────────────────────┘ └────────────────────┘ └────────────────────┘       │
└───────────────────────────────────────────────────────────────────────────┘
* FacilityManager only.  ** only while a SIMULATED item is in view (ITER-00: Devices page).
```

### Mobile (360 px)
```
┌ SpacePulse          Emma        [⏻ Sign out] ┐  row 1, 56 px
│                     Employee                  │
├ Rooms | Devices* ─────────────────────────────┤  row 2: nav links, 48 px tall each
│ [banner]                                       │
│ Rooms (h1, 2xl)                                │
│ ┌ Orion ───────────────────────────────────┐   │  1 column cards
```
At 320 px (reflow) "Sign out" becomes icon-only (`aria-label="Sign out"`, 44×44 px).
**v1.1 — header ≤ 2 rows below `sm` (UX-02):** the SimulationPill is never placed in row 1 below `sm`; it sits at the right end of row 2 (nav row, `ml-auto`, vertically centred). The "Sign out" label is `whitespace-nowrap` and never wraps. Row 1 = brand · UserBlock · Sign out; row 2 = nav links · pill. Total header height < `sm` ≤ 112 px (56 + 48 + borders).
```
┌ SpacePulse          Felix          [⏻ Sign out] ┐  row 1
│                     Facility manager             │
├ Rooms | Devices            [SIMULATION ACTIVE]  ─┤  row 2
```

### Devices — subset of [admin-device-health-and-simulation.md](admin-device-health-and-simulation.md)
```
Devices (h1)
6 devices · 5 online · 1 offline · 0 unknown
┌───────────────┬────────┬─────────────────┬──────────────┬──────────────┐
│ Device        │ Room   │ Evidence        │ Connection   │ Last seen    │  caption "Devices (6)"
├───────────────┼────────┼─────────────────┼──────────────┼──────────────┤
│ sim-orion     │ Orion  │ [SIMULATED]     │ ⊘ Offline    │ 14:02        │  offline/unknown first
│ sim-vega      │ Vega   │ [SIMULATED]     │ ✓ Online     │ 5 s ago      │
│ e84-livelab   │ Lyra   │ (HW-REMOTE)     │ ✓ Online     │ just now     │
└───────────────┴────────┴─────────────────┴──────────────┴──────────────┘
Evidence: SIMULATED — produced by the SpacePulse device simulator. HW-REMOTE — real hardware
operated remotely (Infineon Live Lab). HW-PHYSICAL — real hardware on site.
```
**Subset statement:** ITER-00 Devices implements only the h1, summary line, table (5 columns), evidence legend and states below. **Not** in ITER-00: filters, search, sortable headers, Health column, detail drawer, header-pill popover, `/admin/simulation`. Those remain as specified in admin-device-health-and-simulation.md v1. Mobile (< md): each row becomes a card (`li`) with the same five fields as labelled text ("Room: Orion").

## Components
| Component | Variants | States | Tokens | Accessibility |
|---|---|---|---|---|
| **AppHeader** | full (signed in), minimal (sign-in, product name only) | default; nav item current | `bg-surface`, bottom 1 px `border-border`, z 30, sticky; name `text-xl` 600 `text-text`; nav links `text-text` 500, current: 2 px `primary` underline + `aria-current="page"` | `<header>`; nav `<nav aria-label="Main">`; product name is a link to `/rooms` (signed in) or plain text (sign-in); targets ≥ 44 px on mobile |
| **UserBlock** | inline (≥ sm), two-line (< sm) | — | name `text-sm` 600 `text-text`; role `text-sm` `text-text-muted` | Plain text, not a menu; reads "Emma, Employee" (visually hidden comma via separator `<span aria-hidden>·</span>` + sr-only ","). Role labels: `Employee` → "Employee", `FacilityManager` → "Facility manager" |
| **SignOutButton** | ghost md 40 (desktop), icon+text 44 (mobile), icon-only < 360 px | default, focus-visible, pending ("Signing out…", `aria-busy`) | Button ghost tokens; icon `log-out`; label `whitespace-nowrap` (v1.1) | Always a `<button>`; icon `aria-hidden` |
| **SignInForm** | — | idle, field-error (empty fields), submitting, credentials-error, rate-limited, network/server error, notice (signed-out / session-ended) | card `bg-surface rounded-lg shadow-sm p-6` (p-4 mobile); inputs h 44, `border-border-strong rounded-md`; Button primary lg full width | `<form novalidate>`; visible `<label>`s; `type="email" autocomplete="username"`, `type="password" autocomplete="current-password"`; paste allowed (3.3.8); password toggle (v1.1, UX-05): `<button type="button">` whose content is visible "Show" / "Hide" + `<span class="sr-only"> password</span>` → accessible name "Show password" / "Hide password" (label-in-name, 2.5.3); **no** fixed `aria-label`, **no** `aria-pressed` (state is conveyed by the name change) |
| **ErrorSummary** | single message, list of field links | hidden, shown | `bg-surface` + 4 px left border `danger` + `circle-alert` icon `text-danger`; text `text-text` | v1.1 (UX-01): container `role="group"`, `tabindex="-1"`, `aria-labelledby` = its heading id, `aria-describedby` = id of the message `<p>` (single message) or of the `<ul>` (field links) → focus announces "There is a problem, group, Invalid sign-in"; receives focus on every failed submit (no `role="alert"` → no double announcement) |
| **Notice** (inline info) | info, success | shown until next submit | `bg-surface` + 4 px left border `info` / `success`, icon `info` / `circle-check` | Text also sent once to the global polite announcer |
| **ApiConnectionBanner** (variant of LiveConnectionBanner slot, API reachability) | offline (browser), unreachable, restored | hidden, shown, retrying, restored (auto-hide 5 s) | `bg-surface` + 4 px left border `warning` (offline/unreachable) / `success` (restored); icon `cloud-off` / `circle-check`; z 35, sticky under header | Lost: `role="alert"` once per outage; restored: global polite region; "Retry now" `<button>`; never covers focused element (`scroll-padding-top`); v1.1 (UX-03): if focus is inside the banner when it is removed or switches to "restored", move focus to the page `h1` (fallback `#main`) **before** removal |
| **EvidenceBadge** (= design-system `SimulatedBadge`) | `SIMULATED`, `HW-REMOTE`, `HW-PHYSICAL`, unknown ("Source unknown") | static | exactly as design-system §3.3 / §10 (`bg-sim text-on-sim`; HW-*: `text-text` + 2 px `border-border-strong`; unknown: dashed); `rounded-full`, uppercase `text-xs` +0.04em, min-h 24 px; icons `flask-conical` / `radio-tower` / `cpu` / `circle-help` | Text is the content, icon `aria-hidden`; input mapped verbatim; null/unrecognised → "Source unknown" (never upgraded) |
| **SimulationPill** (global header) | — | shown when ≥ 1 visible item is `SIMULATED` | as EvidenceBadge SIMULATED, text "Simulation active" | Static text in ITER-00 (popover deferred); not a button. Placement: header right group (≥ sm); nav row right end (< sm, v1.1). Compact variant (v1.2, DEF-004) for viewports **< 359 px** (Tailwind `max-[359px]`, same threshold as icon-only Sign out): visible text "Simulated" via CSS generated content on an `aria-hidden` element, tighter padding/gap/tracking, same ink style and `flask-conical` icon; the full text "Simulation active" stays in the DOM as `sr-only`, so DOM text and accessible name are "Simulation active" at every width. At ≥ 359 px the full pill is shown (measured to fit at 359 px; OBS-08 accepted) |
| **RoomCard (minimal)** | list card | default, loading (Skeleton card) | `bg-surface rounded-lg shadow-sm`, p-4 / p-6; name `text-lg` 500; meta `text-sm text-text-muted`; icon `users` | `<ul>` of `<li><article>`; name is `<h2>` (not a link in ITER-00); no status, no badge, no "Free" |
| **DeviceTable / DeviceCard** | table (≥ md), cards (< md) | loading, data, empty, error, stale | header row `bg-surface-muted`; text `text-sm`; deviceId mono; numbers `tabular-nums` | Real `<table>`, `<caption>` "Devices (6)", `th scope="col"` |
| **ConnectionStatus** (device) | Online, Offline, Unknown | — | Online `text-success` + `wifi`; Offline `text-danger` + `wifi-off`; Unknown `text-text-muted` + `circle-help`. Room-status tokens are **not** used (design-system §3.2 rule) | Icon `aria-hidden`; text always present |
| **LastSeen** | relative / absolute / never | ticking | `text-sm text-text-muted tabular-nums`; `<time datetime="ISO">` | Not in a live region; never announced |
| **NotPermitted / NotFound** | — | — | EmptyState (design-system §10) | `h1` focused on arrival |
| **PageHeading** (every page `h1`, v1.1 UX-06 optional) | — | focused | `w-fit` so the focus ring hugs the text | `tabindex="-1"`; focused on route change |
| **PageAlert** (v1.1, UX-04) | after user action, passive | shown | as design-system Alert | `role="alert"` **only** when the alert results from a user action ("Try again" failed). Errors from the initial page load or background refresh/polling are static (no role, no live region) — the connection banner is the only assertive message during an outage. Re-rendering the same message never re-announces |
| **Skeleton**, **EmptyState**, **Button** | per design-system §10 | | | |

### Behaviour rules
- **Connection status** comes from the backend (Offline = no message > 30 s or LWT, [mqtt-status-v1](../../architecture/contracts/mqtt-status-v1.md)). Client safety rule: if the device list could not be refreshed for > 30 s, every row shows **Unknown** with secondary text "No data since 14:02" — stale data is never shown as Online.
- **Last seen** display: < 5 s "just now"; < 60 s "5 s ago" in **5 s steps**; < 60 min "3 min ago"; same day ≥ 1 h "14:02"; older "26 Nov 14:02"; null "Never". Re-render every 5 s (ticking; 5 s steps keep FreshnessLabel's ≤ 10 s spirit with visible motion and avoid per-second churn). Age computed against server time offset if provided (UX-A01).
- **Refresh**: device list re-fetched every 10 s (or replaced by real-time events if the architect provides them; UI unchanged). Rows do not re-order while focus is inside the table; re-sort on next refresh after focus leaves.
- **Sort**: Offline, then Unknown, then Online; within group by deviceId.

## Visual hierarchy and copy (exact strings)
Eye order: sign-in → h1, error summary, fields, button. Shell → page h1, then content; header is quiet (surface, no colour except current-nav underline and the ink SimulationPill).

| Key | Copy |
|---|---|
| Header product name | SpacePulse |
| Skip link | Skip to main content |
| Nav | Rooms · Devices |
| User block | Emma · Employee / Felix · Facility manager |
| Sign out button / pending | Sign out / Signing out… |
| Sign-in h1 / intro | Sign in to SpacePulse / Use your demo account. |
| Labels | Email · Password · password toggle visible "Show" / "Hide" (accessible name "Show password" / "Hide password", v1.1) |
| Submit / pending | Sign in / Signing in… |
| Error summary heading (all errors) | There is a problem |
| Empty email / password (client) | Enter your email · Enter your password |
| Wrong credentials (US-002-AC2) | **Invalid sign-in** (exact; summary body only; no field marked invalid) |
| 429 with `Retry-After` | Too many sign-in attempts. Try again after 22:41. (absolute time = now + Retry-After, 24 h) |
| 429 without header | Too many sign-in attempts. Try again in a minute. |
| Network error on submit | SpacePulse can't be reached. Check your connection and try again. |
| 5xx, 403, 415 or any other non-401/429 response on submit | Sign-in is unavailable right now. Try again in a moment. (generic on purpose: the user cannot fix these; never "Invalid sign-in", which is reserved for 401) |
| Notice after sign-out | You have signed out. |
| Notice after 401 (had session) | Your session has ended. Sign in again to continue. |
| Banner offline (browser) | You're offline. Data shown is from 14:02. · [Retry now] |
| Banner unreachable | Can't reach SpacePulse. Retrying… Data shown is from 14:02. · [Retry now] (omit 2nd sentence if no data yet) |
| Banner restored | Connection restored. |
| 429 on other API calls (Alert in page) | Too many requests. Try again in a moment. |
| Rooms h1 / count | Rooms / 7 rooms (count = rooms returned by the API; 7 in the ITER-00 seed data; 1 → "1 room") |
| Room capacity / equipment | Capacity 6 / items joined with " · " (e.g. "Display · Whiteboard") / none: No equipment listed |
| Rooms loading (sr-only) | Loading rooms… |
| Rooms empty | No rooms available yet. |
| Rooms error | Rooms couldn't be loaded. · [Try again] |
| Devices h1 / summary | Devices / 6 devices · 5 online · 1 offline · 0 unknown |
| Devices caption / columns | Devices (6) / Device · Room · Evidence · Connection · Last seen |
| Device room missing | Not assigned |
| Devices loading (sr-only) | Loading devices… |
| Devices empty | No devices registered yet. |
| Devices error (no data) | Devices couldn't be loaded. · [Try again] |
| Devices stale row secondary | No data since 14:02 |
| Evidence legend | Evidence: SIMULATED — produced by the SpacePulse device simulator. HW-REMOTE — real hardware operated remotely (Infineon Live Lab). HW-PHYSICAL — real hardware on site. |
| Not permitted h1 / body / link | Not permitted / Facility manager access needed. You're signed in as Emma (Employee). / Go to rooms |
| Not found h1 / link | Page not found / Go to rooms |

Copy note: the Not-permitted body refines admin-device-health-and-simulation.md v1 "FacilityManager access needed." to the human-readable role label; meaning unchanged.

## Responsive behavior
| Breakpoint | Layout changes |
|---|---|
| base 360–639 (reflow to 320) | Header max. 2 rows (brand + user + sign out / nav links + SimulationPill at right end), never 3, Sign out never wraps (v1.1); `html { scroll-padding-top }` ≥ actual sticky header height + banner height (header ≤ 112 px + banner; use ≥ 10rem below `lg` or compute from the measured height); UserBlock two-line; rooms 1 column; devices as cards; sign-in card full width, 16 px margin; all targets ≥ 44 px; body ≥ 16 px; no horizontal scroll at 320 |
| md 768 | Rooms 2 columns; devices table |
| lg 1024 | Single-row header, nav inline after brand |
| xl 1280 | Rooms 3 columns; content max-width 1280 px |
| room display / kiosk | Not applicable in ITER-00 |

## States
| State | Behavior and copy |
|---|---|
| Loading | Sign-in: button "Signing in…", `aria-busy`, double submit blocked, fields stay editable. Pages: Skeleton after 300 ms (3 room cards / 4 table rows), container `aria-busy="true"` + sr-only "Loading …". Shell renders immediately. Never show "Free" or Online during loading. |
| Empty | Rooms: "No rooms available yet." Devices: "No devices registered yet." (EmptyState, no action) |
| Error | Page Alert with "Try again" (re-fetch, focus stays on button, then moves to h1 on success). If earlier data exists: keep it, show Alert above the table, apply stale rule. `role="alert"` only when the error follows "Try again" (v1.1, see PageAlert). |
| Disconnected | ApiConnectionBanner. Trigger: browser `offline` event, or a request fails with network error / 502 / 503 / 504 **and** a health ping also fails. Auto-retry ping 5 s, 10 s, 30 s, then every 30 s; "Retry now" pings immediately. Hidden on first successful response → "Connection restored." (5 s). |
| Stale real-time data | Devices: after 30 s without successful refresh, Connection → Unknown + "No data since hh:mm"; Last seen keeps ageing. |
| Unknown sensor/device | "Unknown" / "Never" / "Source unknown" — never blank, never Online/SIMULATED by default. |
| 401 (any API except sign-in) | Clear client session, navigate to `/sign-in?returnUrl=…`, show session-ended notice (only if a session existed; first visit shows no notice). |
| 403 | Route guard (role from session) renders Not permitted in place; Devices nav entry absent for Employees. If the API returns 403 anyway, same view. |
| 429 | Sign-in: summary copy above; button stays enabled (server decides). Other pages: Alert "Too many requests. Try again in a moment." |
| Sign-out | `Signing out…`; regardless of API result clear client state → `/sign-in` with "You have signed out." Browser Back after sign-out must not render guarded content (guard re-checks). |

## Accessibility (WCAG 2.2 AA)
- **Keyboard flow:** Skip link → brand → nav → (pill, static) → Sign out → main. Sign-in: Email → Password → Show password → Sign in; Enter submits. No traps; all focus visible (2 px `focus-ring`, 2 px offset).
- **Focus management:**
  - `/sign-in` initial load (incl. with notice): focus **Email** field.
  - Failed submit (any error): focus **ErrorSummary**; for empty fields its links move focus to the field.
  - Successful sign-in and every other route change: focus the page `h1` (`tabindex="-1"`), update `document.title`.
  - After sign-out: `/sign-in` Email field (notice is announced, not focused).
  - Not permitted / Not found: focus `h1`.
  - "Try again"/"Retry now": focus stays on the button until content replaces it, then page `h1`; banner removal never sends focus to `body` (v1.1: focus moved to page `h1`, fallback `#main`, before the banner content is removed).
- **Announcements:** single global `aria-live="polite"` region (announcer service): "You have signed out.", "Your session has ended. Sign in again to continue.", "Connection restored.". `role="alert"` only for the connection-lost banner (once per outage) and for a PageAlert caused by a user action ("Try again"; v1.1). Sign-in errors are announced by focusing the summary — repeated "Invalid sign-in" is re-announced on each failure because focus moves again. LastSeen ticks and list refreshes are never announced.
- **Errors:** empty-field errors under the field (`text-danger` + icon), `aria-invalid="true"`, `aria-describedby`; credential/429/network errors summary-only, fields not marked invalid (no field hint, AC2). Inputs are never cleared on error.
- **Contrast / non-color:** all tokens pass per design-system §4; every status = icon + text; evidence = text (solid vs outlined vs dashed shape as secondary cue); current nav = underline + `aria-current`, not colour alone.
- **Target size:** ≥ 24×24 everywhere, ≥ 44×44 for mobile primary actions (nav links, Sign out, Sign in, Retry).
- **Reflow/zoom:** 320 px / 400 % without horizontal scroll (device table becomes cards).
- **Reduced motion:** see Motion.

## Motion
Route content opacity fade `--sp-duration-slow` (320 ms, `--ease-standard`); banner slide/fade `--sp-duration-base`. Reduced motion: no transforms, opacity ≤ 120 ms or instant; skeleton pulse off. No looping animation; LastSeen changes text only (no highlight).

## Acceptance checks for UX review (UXR-ITER-00)
| ID | Check |
|---|---|
| UX-SH-01 | Valid sign-in (Emma) lands on `/rooms` with "Emma · Employee" visible in header within 2 s; focus on h1 "Rooms"; title "Rooms — SpacePulse". |
| UX-SH-02 | Wrong credentials show exactly "Invalid sign-in" in the error summary, which receives focus; no field has `aria-invalid`; inputs keep their values; no session cookie created. |
| UX-SH-03 | Empty submit lists "Enter your email" / "Enter your password" with links to fields; fields marked invalid. |
| UX-SH-04 | 429 shows the rate-limit copy (with absolute time when `Retry-After` present). |
| UX-SH-05 | Deep link to `/admin/devices` without session → `/sign-in?returnUrl=…`; after Felix signs in → Devices. |
| UX-SH-06 | Expired/removed session + any API call → `/sign-in` with "Your session has ended…" announced. |
| UX-SH-07 | Sign out → `/sign-in`, "You have signed out." announced; Back does not show guarded content. |
| UX-SH-08 | Emma: no "Devices" nav; typing `/admin/devices` shows Not permitted with h1 focused. Felix: nav entry present with `aria-current` when active. |
| UX-SH-09 | Rooms: one card per room returned by the API (7 with the ITER-00 seed data) with name, "Capacity n", equipment or "No equipment listed"; no status, no "Free" anywhere. |
| UX-SH-10 | Devices: table with caption, 5 columns, offline/unknown first; each row has an EvidenceBadge with text; legend present; header "Simulation active" pill present when any row is SIMULATED; badge never shows HW-* for missing evidence. |
| UX-SH-11 | Last seen ticks in 5 s steps without announcements; stopping the API for > 30 s turns rows Unknown with "No data since hh:mm" and shows the unreachable banner; restoring shows "Connection restored." |
| UX-SH-12 | 360 px and 320 px: no horizontal scroll, header shows name + role, devices as cards, targets ≥ 44 px. |
| UX-SH-13 | Keyboard-only run of all flows; visible focus; skip link works; axe: 0 serious/critical violations — v1.1: axe also run on the sign-in **error state** (summary shown) and the empty-submit state. |
| UX-SH-16 (v1.1) | ErrorSummary has `role="group"`, `aria-labelledby` + `aria-describedby` resolving to the message; password toggle name is "Show password"/"Hide password" with visible "Show"/"Hide", no `aria-pressed`/fixed `aria-label`. |
| UX-SH-17 (v1.1) | 360 px Devices (Felix, pill shown): header exactly 2 rows, "Sign out" on one line; a focused element is never hidden under the sticky header. |
| UX-SH-18 (v1.1) | Focus on "Retry now" + connection restored → focus on page `h1`, not `body`. Background poll failure during outage produces no second `role="alert"`. |
| UX-SH-14 | Reduced-motion setting removes transforms/pulse. |
| UX-SH-15 | Only design-system tokens used (no raw hex / Tailwind default palette in templates). |

## Open questions
- **Architect:** device list endpoint fields (`deviceId, roomName|null, evidence, connection, lastSeenAt`) and refresh mechanism (10 s polling assumed for ITER-00); does sign-in 429 send `Retry-After`; is `GET /health` usable by the browser as reachability ping; server time offset available?
- **Product-owner:** show demo account names (not passwords) on the sign-in page as a hint? Default in this spec: no hint.

## Changelog
- 2026-11-28 — v1 clarification (UXR-FEAT-001-c1, no behaviour change): rooms count example 6 → 7 to match seed data (wireframe, copy table, UX-SH-09 now "one card per room returned"); sign-in generic-error copy row now names 403/415/other non-401/429 responses explicitly (confirms code review CR-01).
- 2026-11-28 — **v1.1** (approved by orchestrator, from UXR-FEAT-001-c1): UX-01 ErrorSummary `role="group"` + `aria-describedby`, axe scan of error state; UX-02 header ≤ 2 rows below `sm` (pill in nav row), Sign out `whitespace-nowrap`, `scroll-padding-top` ≥ header + banner; UX-03 focus to page `h1` when the banner is removed while focused; UX-04 PageAlert `role="alert"` only after a user action; UX-05 password toggle visible "Show"/"Hide" + sr-only " password", no fixed `aria-label`/`aria-pressed`; UX-06 optional `w-fit` on page `h1`. New checks UX-SH-16…18; UX-SH-13 extended.
- 2026-11-28 — **v1.2** (documentation only, approved by orchestrator, from UXR-FEAT-001-c2 UX-09): records the implemented DEF-004 compact SimulationPill (< 359 px: visible "Simulated" via CSS generated content, accessible name "Simulation active"); OBS-08 accepted — the threshold is < 359 px (not < 360 px) for both the compact pill and the icon-only Sign out, because the full pill fits at 359 px (QA c4).
