# Accessibility requirements — WCAG 2.2 AA

Owner: ux-designer · Version 1 · Draft. Applies to every SpacePulse screen. Automated checks never prove conformance on their own.

## Requirements checklist
| SC | Requirement in SpacePulse | Verify |
|---|---|---|
| 1.1.1 Non-text content | Icons with meaning have text next to them; decorative icons `aria-hidden`; charts have text summary/table | axe + manual |
| 1.3.1 Info & relationships | Landmarks (header/nav/main), one `h1`, tables with `th scope`, `fieldset/legend` for time/duration groups, lists for room results | axe + manual |
| 1.3.2 Meaningful sequence | DOM order = visual order (filters → results → detail) | keyboard walk |
| 1.3.5 Identify input purpose | `autocomplete="username"` / `"current-password"` on sign-in | manual |
| 1.4.1 Use of colour | Every status = icon + label (+ dashed border for Unknown); trends have text | manual, greyscale screenshot |
| 1.4.3 / 1.4.11 Contrast | Pairs in [design-system.md §4](design-system.md#4-contrast-results); controls/borders/focus ≥ 3:1 | contrast tool + axe, light & dark |
| 1.4.4 / 1.4.10 Resize & reflow | 200 % zoom; 320 px without horizontal scroll (board grid offers list view) | manual |
| 1.4.12 Text spacing | No clipping with increased spacing; no fixed-height badges | bookmarklet |
| 1.4.13 Content on hover/focus | Tooltips dismissible (Esc), hoverable, persistent; prefer click popovers | manual |
| 2.1.1 / 2.1.2 Keyboard, no trap | All actions keyboard-operable incl. TimeSlotPicker, dialog, board tile selection | keyboard walk |
| 2.2.1 Timing adjustable | Auto-release is a real-time event (exception); users get an advance warning and one-step "Check in"; toasts with important actions never auto-dismiss | manual |
| 2.2.2 Pause, stop, hide | Live board has "Pause live updates"; no auto-scrolling tickers | manual |
| 2.3.1 Three flashes | Highlight is a single fade; nothing flashes | manual |
| 2.4.1 Bypass blocks | Skip link to `main` | keyboard |
| 2.4.2 Page titled | Route titles per [interaction-patterns.md §1](interaction-patterns.md#1-navigation-and-information-architecture) | e2e |
| 2.4.3 Focus order | Logical; dialogs contain focus; route change → `h1` | keyboard |
| 2.4.6 Headings & labels | Descriptive, e.g. "Available times on Tue 3 Dec" | review |
| 2.4.7 Focus visible | 2 px `focus-ring` + offset, ≥ 3:1 | manual |
| **2.4.11 Focus not obscured (min)** | Sticky header, banner and toasts never fully cover the focused element: `scroll-padding-top`; toasts don't overlap mobile bottom nav or focused controls | keyboard at 320 px & 1920 px |
| 2.5.3 Label in name | Visible text included in accessible name ("Book Orion") | axe |
| **2.5.7 Dragging movements** | No drag-only interaction; slot range by click-click or selects | manual |
| **2.5.8 Target size (min)** | ≥ 24×24 CSS px everywhere; design targets 44×44 mobile primary, 48×48 board/kiosk | devtools measure |
| 3.1.1 Language | `<html lang="en">` | axe |
| 3.2.1 / 3.2.2 On focus/input | Filter changes update results but never navigate or move focus | manual |
| **3.2.6 Consistent help** | "How check-in works" link in the same place (user menu) on every page | review |
| 3.3.1–3.3.3 Errors | Text errors next to field, linked; suggestions (next free slots on conflict) | manual + e2e |
| 3.3.4 Error prevention | Bookings cancellable; release/cancel confirmed by dialog | e2e |
| **3.3.7 Redundant entry** | Filters carry into BookingForm; input kept after errors | e2e |
| **3.3.8 Accessible authentication** | Demo sign-in without cognitive tests; password managers/paste allowed | manual |
| 4.1.2 Name, role, value | Native controls; `aria-pressed` on slots; dialogs labelled | axe |
| 4.1.3 Status messages | Global polite region, throttled per [interaction-patterns.md §5](interaction-patterns.md#5-screen-reader-live-announcements) | screen-reader spot check |

Also required: `prefers-reduced-motion` honoured (design-system §7); dark mode contrast re-verified; status distinguishable in greyscale.

## Focus management summary
Route change → new view `h1` (`tabindex="-1"`) + `document.title`. Dialogs: native `<dialog>` / verified CDK, focus inside, Esc closes, focus returns to trigger. After async actions focus goes to the result (confirmation heading, booking status line), never lost to `body`.

## Verification plan (qa-engineer / UX review)
1. axe-core via Playwright on every route and key states (loading, empty, error, disconnected, dialog open), tags `wcag2a, wcag2aa, wcag21aa, wcag22aa`.
2. Keyboard-only walkthrough of J1–J4 ([journeys.md](journeys.md)).
3. NVDA (Windows) spot check: booking flow + one live announcement + dialog.
4. 320 px / 200 % zoom reflow; reduced motion on; dark theme.
5. Browser CVD emulation (protanopia, deuteranopia, tritanopia) on the board.
6. Projector check: 1920×1080 at 3–6 m (status labels readable, SIMULATED visible).

Report each as PASSED / FAILED / NOT_RUN with evidence.
