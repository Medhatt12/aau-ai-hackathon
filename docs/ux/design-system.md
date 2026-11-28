# SpacePulse Design System — "Calm Signal"

| Field | Value |
|---|---|
| Owner | ux-designer |
| Version | 1 (INIT-T03, 2026-11-27) |
| Status | Draft — visual direction Accepted (DEC-011, 2026-11-27) |
| Applies to | Angular (standalone, Signals) + Tailwind CSS |
| Organization design system | None. No Infineon branding (not requested; reversible assumption). Repository tokens are the source of truth. |

Rationale: [visual-direction.md](visual-direction.md) · Interaction rules: [interaction-patterns.md](interaction-patterns.md) · A11y: [accessibility.md](accessibility.md)

## 1. Token architecture
```
primitive hex (never used by components)
  └─► semantic role  --sp-*  (light + dark values, tokens.css)
        └─► Tailwind theme variable (@theme inline) ─► utilities (bg-surface, text-status-free …)
```
1. **Single source:** one token file (e.g. `frontend/src/styles/tokens.css`, path chosen by angular-developer). No hex values elsewhere.
2. Components use **semantic tokens only**; raw hex/rgb or arbitrary values (`bg-[#…]`) in features are review findings.
3. Disable Tailwind's default palette (`--color-*: initial;`) so primitives can't be used by accident.
4. Naming: `--sp-<category>-<role>[-<variant>]`; Tailwind drops the prefix (`--sp-color-status-free` → `text-status-free`).
5. Mapping targets **Tailwind v4 (CSS-first `@theme`)**; verify the pinned version at scaffold. v3 equivalent: `theme.extend.colors.surface = 'var(--sp-color-surface)'`.

## 2. Primitive palette
Explicit hex (equal to the Tailwind v3 palette, kept explicit so v4's OKLCH defaults cannot drift contrast).

| Primitive | Hex | Primitive | Hex |
|---|---|---|---|
| ink-950 | `#020617` | ocean-800 | `#155e75` |
| ink-900 | `#0f172a` | ocean-700 | `#0e7490` |
| ink-800 | `#1e293b` | ocean-400 | `#22d3ee` |
| ink-600 | `#475569` | leaf-700 / leaf-400 / leaf-50 | `#15803d` / `#4ade80` / `#f0fdf4` |
| ink-500 | `#64748b` | rose-700 / rose-400 / rose-50 | `#be123c` / `#fb7185` / `#fff1f2` |
| ink-400 | `#94a3b8` | violet-700 / violet-300 / violet-50 | `#6d28d9` / `#c4b5fd` / `#f5f3ff` |
| ink-300 | `#cbd5e1` | amber-700 / amber-400 / amber-50 | `#b45309` / `#fbbf24` / `#fffbeb` |
| ink-100 | `#f1f5f9` | red-700 / red-400 | `#b91c1c` / `#f87171` |
| ink-50 | `#f8fafc` | white | `#ffffff` |

## 3. Semantic color roles
### 3.1 Base
| Token `--sp-color-*` | Utility | Light | Dark | Usage |
|---|---|---|---|---|
| `bg` | `bg-bg` | ink-50 | ink-950 | Page background |
| `surface` | `bg-surface` | white | ink-900 | Cards, header, dialogs |
| `surface-raised` | `bg-surface-raised` | white + shadow | ink-800 | Popovers, toasts |
| `surface-muted` | `bg-surface-muted` | ink-100 | ink-800 | Table header, skeleton, unknown fill |
| `text` | `text-text` | ink-900 | ink-50 | Body, headings |
| `text-muted` | `text-text-muted` | ink-600 | ink-400 | Secondary text (still ≥ 4.5:1) |
| `border` | `border-border` | ink-300 | ink-800 | **Decorative** dividers only |
| `border-strong` | `border-border-strong` | ink-500 | ink-500 | Control boundaries (≥ 3:1) |
| `primary` / `primary-hover` | `bg-primary` | ocean-700 / ocean-800 | ocean-400 / cyan-300 `#67e8f9`¹ | Primary actions, links, selected |
| `on-primary` | `text-on-primary` | white | ink-950 | On primary |
| `focus-ring` | `outline-focus-ring` | ocean-700 | ocean-400 | 2 px outline, 2 px offset |
| `danger` / `on-danger` | `text-danger` | red-700 / white | red-400 / ink-950 | Errors, destructive |
| `warning` | `text-warning` | amber-700 | amber-400 | Warnings, reconnecting |
| `success` | `text-success` | leaf-700 | leaf-400 | Confirmations |
| `info` | `text-info` | ocean-700 | ocean-400 | Neutral info |

¹ Not separately computed; lighter than ocean-400, so ink-950 on it ≥ 11.16:1.

### 3.2 Status roles (live room status)
Always **color + icon + text**. Icons: Lucide names, verify in pinned version.

| Status | Label (exact) | Icon | Fg token light → dark | Subtle bg light → dark | Shape cue |
|---|---|---|---|---|---|
| `free` | **Free** | `circle-check` | `status-free` `#15803d` → `#4ade80` | `#f0fdf4` → ink-900 | solid 2 px border |
| `occupied` | **Occupied** | `circle-dot` | `status-occupied` `#be123c` → `#fb7185` | `#fff1f2` → ink-900 | solid 2 px border |
| `reserved` | **Booked** / **Checked-in** (booking status, FEAT-003 US-009-AC1) | `calendar-clock` | `status-reserved` `#6d28d9` → `#c4b5fd` | `#f5f3ff` → ink-900 | solid 2 px border |
| `awaiting_check_in` | **Awaiting check-in** | `hourglass` | `status-ghost` `#b45309` → `#fbbf24` | `#fffbeb` → ink-900 | solid border + "Releases 10:10" |
| `unknown` | **Unknown** | `circle-help` | `status-unknown` `#475569` → `#94a3b8` | `#f1f5f9` → ink-900 | **dashed** 2 px border + diagonal hatch on tile + reason ("No sensor", "No data since 10:02") |

Rules: unknown never shares hue/icon/border with free; free requires fresh occupancy (`Vacant`) and no active booking ([interaction-patterns.md §2](interaction-patterns.md#2-room-status-derivation-display-contract)); status colours are never used for non-status meaning; in dark mode chips use the surface + coloured border/text (no tinted fill). Hatch is a functional pattern on tile backgrounds only; label text always sits on a solid fill.

### 3.3 Provenance
| Token | Light | Dark | Usage |
|---|---|---|---|
| `sim` / `on-sim` | ink-900 fill / white | ink-50 fill / ink-900 | Evidence badge `SIMULATED` (solid ink chip — no status chip is solid ink) |
| `text` + `border-strong` | ink-900 text, 2 px ink-500 border on surface | ink-50 text, ink-500 border | Evidence badges `HW-REMOTE` and `HW-PHYSICAL` (outlined ink chips; contrast per §4: 17.85 / 4.76 light, 17.06 / 3.75 dark) |
| estimate | `text-muted` + "≈" + "Estimated" label | same | Estimated sustainability values |

## 4. Contrast results
**Method:** WCAG 2.x relative luminance (sRGB linearisation `c≤0.04045 ? c/12.92 : ((c+0.055)/1.055)^2.4`; `L=0.2126R+0.7152G+0.0722B`; ratio `(L1+0.05)/(L2+0.05)`), **calculated by hand by the ux-designer; no contrast tool executed.** Single-colour-on-white values agree with commonly published ratios (slate-600 7.58, green-700 5.02, amber-700 5.02, red-700 6.47). Machine verification required at implementation.

Luminances: white 1 · ink-50 .9535 · ink-100 .9085 · ink-900 .00882 · ink-950 .00205 · ink-800 .02178 · ink-600 .0886 · ink-500 .1707 · ink-400 .3595 · ocean-700 .1460 · ocean-800 .0945 · ocean-400 .5310 · leaf-700 .1594 · leaf-50 .9531 · leaf-400 .5526 · rose-700 .1171 · rose-50 .9058 · rose-400 .3401 · violet-700 .0978 · violet-50 .9073 · violet-300 .5188 · amber-700 .1591 · amber-50 .9625 · amber-400 .5790 · red-700 .1123 · red-400 .3296.

**Light**
| Fg | Bg | Ratio | Need | |
|---|---|---|---|---|
| text ink-900 | white / ink-50 / ink-100 | 17.85 / 17.06 / 16.30 | 4.5 | PASS |
| text-muted ink-600 | white / ink-50 / ink-100 | 7.58 / 7.24 / 6.92 | 4.5 | PASS |
| border-strong ink-500 | white / ink-50 | 4.76 / 4.55 | 3.0 | PASS |
| white | primary ocean-700 / hover ocean-800 | 5.36 / 7.27 | 4.5 | PASS |
| primary, link, focus ocean-700 | white / ink-50 | 5.36 / 5.12 | 4.5 / 3.0 | PASS |
| free leaf-700 | white / leaf-50 | 5.02 / 4.79 | 4.5 | PASS |
| occupied rose-700 | white / rose-50 | 6.28 / 5.72 | 4.5 | PASS |
| reserved violet-700 | white / violet-50 | 7.10 / 6.48 | 4.5 | PASS |
| ghost amber-700 | white / amber-50 | 5.02 / 4.84 | 4.5 | PASS |
| unknown ink-600 | ink-100 | 6.92 | 4.5 | PASS |
| unknown dashed border ink-500 | white | 4.76 | 3.0 | PASS |
| danger red-700 ↔ white | | 6.47 | 4.5 | PASS |
| on-sim white | ink-900 | 17.85 | 4.5 | PASS |

**Dark**
| Fg | Bg | Ratio | Need | |
|---|---|---|---|---|
| text ink-50 | ink-900 / ink-950 / ink-800 | 17.06 / 19.28 / 13.98 | 4.5 | PASS |
| text-muted ink-400 | ink-900 / ink-800 / ink-950 | 6.96 / 5.70 / 7.87 | 4.5 | PASS |
| border-strong ink-500 | ink-900 | 3.75 | 3.0 | PASS |
| primary / focus ocean-400 | ink-900 | 9.88 | 4.5 | PASS |
| on-primary ink-950 | ocean-400 | 11.16 | 4.5 | PASS |
| free leaf-400 | ink-900 / ink-800 | 10.24 / 8.39 | 4.5 | PASS |
| occupied rose-400 | ink-900 / ink-800 | 6.63 / 5.44 | 4.5 | PASS |
| reserved violet-300 | ink-900 / ink-800 | 9.67 / 7.92 | 4.5 | PASS |
| ghost amber-400 | ink-900 / ink-800 | 10.69 / 8.76 | 4.5 | PASS |
| unknown ink-400 | ink-900 | 6.96 | 4.5 | PASS |
| danger red-400 | ink-900 | 6.45 | 4.5 | PASS |
| on-sim ink-900 | ink-50 | 17.06 | 4.5 | PASS |

Not verified: CVD distinguishability (free vs awaiting check-in closest under deuteranopia; mitigated by icon/label/countdown) — `NOT_RUN`. Decorative `border` intentionally not checked.

## 5. Typography
Inter variable (self-hosted, OFL), fallback `ui-sans-serif, system-ui, "Segoe UI", Roboto, sans-serif`; mono `ui-monospace, "Cascadia Mono", Consolas, monospace` for device IDs. Live numbers use `tabular-nums`.

| `--text-*` | Size/line | Weight | Use |
|---|---|---|---|
| xs | 12/16 | 500 | Badge meta only |
| sm | 14/20 | 400–500 | Dense desktop tables, timestamps |
| base | 16/24 | 400 | Body (minimum on mobile) |
| lg | 18/28 | 500 | Card titles |
| xl | 20/28 | 600 | Section headings, board room names |
| 2xl | 24/32 | 600 | h1 mobile |
| 3xl | 30/36 | 700 | h1 desktop, KPI values |
| 4xl | 36/40 | 700 | Board KPI values |
| display | 56/60 | 700 | Board hero counts |

Board mode sets `html { font-size: 125% }` so the whole rem scale grows.

## 6. Spacing, radius, borders, elevation, z-index
| Category | Tokens |
|---|---|
| Spacing | Tailwind `--spacing: 0.25rem`; steps 1,2,3,4,6,8,12,16. Card padding 16 mobile / 24 desktop |
| Radius | `sm` 4 px (badges), `md` 8 px (inputs, buttons), `lg` 12 px (cards, dialogs), `full` (chips) |
| Border | 1 px default; 2 px status borders, focus outline, selected |
| Shadow | `sm` 0 1px 2px rgb(15 23 42/.06); `md` 0 4px 12px rgb(15 23 42/.10); `lg` 0 12px 32px rgb(15 23 42/.18). Dark: no shadows, use `surface-raised` + border |
| z-index | header 30, banner 35, toast 50, dialog 60; pages set `scroll-padding-top` = header + banner height (2.4.11) |

## 7. Motion
| Token | Value | Use |
|---|---|---|
| `--sp-duration-fast` | 120 ms | hover/press/focus |
| `--sp-duration-base` | 200 ms | dialog, toast, panel |
| `--sp-duration-slow` | 320 ms | route content fade |
| `--sp-duration-highlight` | 1200 ms | one-shot status-change background fade (no blinking) |
| `--ease-standard` | cubic-bezier(0.2,0,0,1) | default |
| `--ease-exit` | cubic-bezier(0.3,0,1,1) | leaving |

Reduced motion: transforms removed (instant or ≤120 ms opacity); status highlight replaced by static "Changed hh:mm" marker for 10 s; skeleton pulse off; no looping animation anywhere (the "Live" dot is static).

## 8. Breakpoints
| Token | Min | Target |
|---|---|---|
| base | 0 | Phones 360–639 (reflow down to 320) — booking fully usable |
| `sm` | 40rem / 640 | Large phone |
| `md` | 48rem / 768 | Tablet, 2-col cards |
| `lg` | 64rem / 1024 | List + detail split, top nav |
| `xl` | 80rem / 1280 | Desktop |
| `3xl` | 120rem / 1920 | Projector/status board (custom) |

Task screens max-width 1280 px; board full width, 32 px margins. Targets: ≥ 24×24 px minimum, ≥ 44×44 px mobile primary, ≥ 48×48 px board/kiosk touch.

## 9. Tailwind v4 mapping
| Design token | CSS var | Theme var | Utility |
|---|---|---|---|
| Page bg / surfaces | `--sp-color-bg`, `-surface`, `-surface-raised`, `-surface-muted` | `--color-bg` … | `bg-surface` |
| Text | `--sp-color-text`, `-text-muted` | `--color-text`, `--color-text-muted` | `text-text-muted` |
| Borders | `--sp-color-border`, `-border-strong` | `--color-border*` | `border-border-strong` |
| Primary | `--sp-color-primary`, `-primary-hover`, `-on-primary` | `--color-primary*` | `bg-primary hover:bg-primary-hover text-on-primary` |
| Focus | `--sp-color-focus-ring` | `--color-focus-ring` | `focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-focus-ring` |
| Feedback | `--sp-color-{danger,on-danger,warning,success,info}` | `--color-*` | `text-danger` |
| Status ×5 | `--sp-color-status-{free,occupied,reserved,ghost,unknown}[-subtle]` | `--color-status-*` | `text-status-free bg-status-free-subtle border-status-free` |
| Simulated | `--sp-color-sim`, `-on-sim` | `--color-sim*` | `bg-sim text-on-sim` |
| Fonts | — | `--font-sans`, `--font-mono` | `font-sans` |
| Type | — | `--text-xs…--text-display` (+`--line-height`) | `text-display` |
| Radius | — | `--radius-sm/md/lg` | `rounded-lg` |
| Shadow | `--sp-shadow-*` | `--shadow-sm/md/lg` | `shadow-md` |
| Easing | — | `--ease-standard`, `--ease-exit` | `ease-standard` |
| Duration | `--sp-duration-*` | (no v4 namespace) | `duration-(--sp-duration-base)` |
| Breakpoint | — | `--breakpoint-3xl: 120rem` | `3xl:grid-cols-6` |
| Dark | `.dark` on `<html>` | `@custom-variant dark (&:where(.dark, .dark *));` | semantic vars switch automatically |

```css
@import "tailwindcss";
@custom-variant dark (&:where(.dark, .dark *));
:root { --sp-color-bg:#f8fafc; --sp-color-surface:#ffffff; --sp-color-text:#0f172a;
        --sp-color-status-free:#15803d; --sp-color-status-free-subtle:#f0fdf4; /* … */ }
.dark { --sp-color-bg:#020617; --sp-color-surface:#0f172a; --sp-color-text:#f8fafc;
        --sp-color-status-free:#4ade80; --sp-color-status-free-subtle:#0f172a; /* … */ }
@theme inline {
  --color-*: initial;
  --color-bg: var(--sp-color-bg);
  --color-surface: var(--sp-color-surface);
  --color-status-free: var(--sp-color-status-free);
  /* … */
  --breakpoint-3xl: 120rem;
}
```
(Illustrative; angular-developer verifies syntax against the pinned Tailwind version.) Default theme **light**; toggle + `prefers-color-scheme` initial value; dark optional for first implementation.

## 10. Component inventory
Common contract: native elements; `:focus-visible` 2 px `focus-ring` + 2 px offset; targets ≥ 24×24 (≥ 44×44 mobile primary); disabled controls explain why via helper text. Path suggestion `frontend/src/app/shared/ui/<component>/`.

| Component | Purpose / anatomy | Variants | States | Tokens | Accessibility |
|---|---|---|---|---|---|
| **StatusBadge** | Room status: `[icon] Label · secondary` ("until 14:00", "Releases 10:10", "No data since 10:02") | free, occupied, reserved (Booked/Checked-in), awaiting_check_in, unknown; sizes sm 24 px / md 28 px / board 40 px | static; changed (one-shot highlight); simulated (adjacent SimulatedBadge) | `text-status-*`, `bg-status-*-subtle`, 2 px border (dashed for unknown), `rounded-sm` | Non-interactive; text is the content; icon `aria-hidden`; never icon-only |
| **OccupancyIndicator** | Sensor-derived occupancy, separate from booking (FEAT-003) | `presence`: "Occupied" / "Vacant" / "Unknown — no sensor data since 10:02" / "Unknown — No sensor"; `count` (only if contract provides; "≈ 3 people"); `aggregate` (stacked bar + text counts + "5 of 6 rooms reporting") | loading, fresh, unknown, simulated | status tokens, `surface-muted` | Bar `aria-hidden`; text counts are the equivalent; wording never "seen/camera" |
| **RoomCard** | Name (h3 link) · location · capacity + equipment (icon+text) · StatusBadge (now) · slot availability ("Available 10:00–11:00" / "Booked 10:00–10:30") · SimulatedBadge · **Book** | list (desktop), compact (mobile), selected (2 px primary border, `aria-current`), tile (board) | default, hover (shadow-md), focus-within, loading (Skeleton), unavailable-for-slot ("View times" instead of Book), live unknown (future booking still allowed) | `bg-surface`, `rounded-lg`, `shadow-sm` | `li`/`article`, not one giant link; Book name includes room ("Book Orion") |
| **BookingForm** | Room summary · date (`input type=date`, ≤ 14 days ahead) · start (`select`, 15-min) · duration (radio 30/60/90/120/Other→end select; 15 min–4 h) · title (opt., ≤80) · attendees (≤ capacity) · **Book room** / Cancel | — | idle, validating (on blur after edit + submit), submitting ("Booking…", `aria-busy`, no double submit), success, conflict ("Room already booked"), validation error (messages from FEAT-002 AC), network/server error (input kept), permission denied | inputs `border-border-strong`, `rounded-md`; error `text-danger` + icon | Visible labels; "(required)" text; errors linked via `aria-describedby`, `aria-invalid`; focus to error summary on failed submit; never clear input |
| **TimeSlotPicker** | Visual day view of slots; prev/next day; **always paired with BookingForm selects**; no drag | vertical (mobile) / horizontal (desktop) | slot: free (button), selected ("Selected", primary fill + check), booked ("Booked", `lock`, not focusable, no names — BR-009), yours ("Your booking"), past; loading; error | `surface-muted`, primary, `border-border-strong` | `fieldset`/`legend` "Available times on Tue 3 Dec"; slot buttons `aria-pressed`, names "10:00–10:15, free"; ≥ 44 px rows on mobile; click-start/click-end range (2.5.7) |
| **LiveConnectionBanner** | Real-time channel health | connected (no banner; header "● Live · updated 5 s ago"), paused/reconnecting after 10 s (warning: "Live updates paused — reconnecting. Showing data from 14:02."), disconnected ("Live updates unavailable. Rooms without data for 30 s are shown as Unknown." + **Retry**), restored (success, auto-hide 5 s) | as variants | `bg-surface` + 4 px left border warning/danger/success | Paused/restored via global polite region; disconnected `role="alert"` once; never covers focus |
| **FreshnessLabel** | `<time>` "Updated 12 s ago" → absolute after 1 h; stale: "Last data 14:02" + icon | normal, stale | — | `text-muted`, `tabular-nums` | Updates ≤ every 10 s, **not** in a live region |
| **SimulatedBadge** (evidence badge) | Evidence label wherever device data appears (BR-018) | `SIMULATED` (solid ink, `flask-conical`); `HW-REMOTE` (outlined ink, `radio-tower`, tooltip/info "Real hardware operated remotely (Infineon Live Lab)"); `HW-PHYSICAL` (outlined ink, `cpu`); `unknown` ("Source unknown", dashed outline); global header pill ("Simulation active — details") when any visible data is simulated | — | SIMULATED: `bg-sim text-on-sim`; HW-*: `text-text` + 2 px `border-border-strong`; `rounded-full`, uppercase xs +0.04em, ≥ 24 px | Label exactly as reported by backend; never upgrade (missing → "Source unknown", never HW-*); HW-REMOTE never shown as HW-PHYSICAL; visible in board mode; text is the content, icon `aria-hidden` |
| **KpiTile** | Question-phrased label · value + unit (`tabular-nums`) · comparison · value class (Measured / Estimated ≈ / SIMULATED) · FreshnessLabel · info (method, baseline) | sm, board | loading, value, empty ("No data yet for this period"), partial ("Based on 5 of 6 rooms"), stale (keep contrast + "stale" label), unknown ("—", "Unknown — no sensor data", never 0), error (Retry) | `bg-surface`, `text-3xl/4xl` | Value+unit one text node; info is a button; no colour-only trend |
| **EcoPointsChip** | Balance / delta (FEAT-006, later) | balance ("120 EcoPoints"), gain ("+15"), deduction ("−10" + reason link), pending/eligible ("Eligible for EcoPoints") | — | balance/gain `text-success`; deduction `text-text` + `minus-circle` (no alarm red) | Balance chip is a link "EcoPoints: 120. View history" |
| **Toast / Alert** | Toast = transient personal/action feedback; Alert = inline persistent | success, info, warning, error; ≤ 1 action | Max 3 stacked; success/info auto-dismiss 8 s (pause on hover/focus); warning/error and ghost warnings persist until dismissed; everything also in notification list | `bg-surface-raised`, `shadow-md`, 4 px left border + icon | Announced via global polite region (errors: alert); focus not stolen; "Dismiss notification" button |
| **Dialog** | Confirm consequential actions | confirm, destructive (`danger` primary), info; mobile bottom-sheet styling | open, submitting, error inside dialog | `bg-surface`, `rounded-lg`, `shadow-lg`, backdrop ink-950/50 % | Native `<dialog>.showModal()` or verified CDK; focus to least-destructive button; Esc closes; focus returns to trigger; `aria-labelledby/-describedby`; verb labels ("Release room", "Keep booking") |
| **EmptyState** | Small line icon · one-line reason · one next action | — | — | `text-muted` | Icon decorative; heading level fits context |
| **Skeleton** | Layout-shaped `surface-muted` blocks, shown after 300 ms | text, card, tile, table row | animated (opacity pulse ≤ 1/1.5 s) / static (reduced motion) | `surface-muted` | Container `aria-busy="true"` + visually hidden "Loading rooms…" |
| **Button** | Base action | primary, secondary (outline), ghost, danger; sm 32 / md 40 / lg 48 px | default, hover, active, focus-visible, disabled, loading (spinner + "Booking…", width kept) | primary/danger tokens | Icon-only needs `aria-label`, ≥ 40×40 px |

## 11. Governance
Request (need, feature, why existing doesn't fit) → ux-designer updates this file (version + changelog + contrast) → angular-developer implements in token file / shared UI → verified in `UXR-<FEAT>-c<n>`. Deprecate one iteration before removal. Deprecated: none.

## 12. Changelog
| Version | Date | Change |
|---|---|---|
| 1 | 2026-11-27 | Initial tokens, status semantics, contrast, Tailwind v4 mapping, components (INIT-T03); copy aligned with FEAT-002..004 |
| 1.1 | 2026-11-27 | Visual direction accepted (DEC-011); no Infineon branding; evidence badge variants SIMULATED / HW-REMOTE / HW-PHYSICAL / unknown (INIT-c3) |
