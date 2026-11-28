# Visual direction — "Calm Signal"

| Field | Value |
|---|---|
| Owner | ux-designer · Version 1 · Status: **Accepted** by the human on 2026-11-27 (DEC-011). No Infineon branding (not requested; reversible assumption). |

## Idea
A building has a pulse; SpacePulse makes it **legible, not loud**. The interface is calm, neutral and precise, so that the few things that matter — a room's status, a countdown, a SIMULATED label, an estimate — stand out instantly. Intelligence is expressed through clarity and honesty (clear states, visible freshness, labelled estimates), sustainability through restraint (no greenwashing visuals, no leaf wallpaper).

Mood words: **calm · precise · trustworthy · light-footed · honest**. Not: futuristic neon, surveillance control-room, gamified arcade.

## Principles
1. **Status first.** On every screen the first thing the eye lands on answers "Can I use this room / what needs my attention?"
2. **One loud thing at a time.** Neutral canvas; colour is reserved for status, primary action and provenance.
3. **Honest data.** Every live value shows freshness; unknown is visibly unknown; estimates say "Estimated"; simulated says "SIMULATED".
4. **Respectful.** Presence, never people; positive, fair gamification; no shaming.
5. **Projector-proof.** Light theme, large type, thick borders, no thin pastel lines.

## Typography
Inter (variable) — neutral, very legible at small and projector sizes, excellent tabular figures for times and counts. Scale and weights: [design-system.md §5](design-system.md#5-typography). Headings semibold; sentence case everywhere; numbers use tabular figures.

## Palette rationale
| Role | Choice | Why |
|---|---|---|
| Neutrals ("ink") | Slate scale | Cool, calm, high contrast; lets status colours carry meaning |
| Primary ("ocean") | Deep teal `#0e7490` | Technology + water/air association without the "eco green" cliché; distinct from the Free green so actions are not confused with status |
| Free | Green `#15803d` | Conventional "available" |
| Occupied | Rose `#be123c` | Conventional "in use", softer than alarm red (danger uses red `#b91c1c`) |
| Reserved / Booked | Violet `#6d28d9` | Clearly different from green and rose, also under protan/deutan vision |
| Awaiting check-in | Amber `#b45309` | Attention, time-bound, paired with countdown |
| Unknown | Neutral slate, dashed, hatched | Deliberately *no* hue: absence of knowledge, never confused with free |
| Evidence (SIMULATED / HW-REMOTE / HW-PHYSICAL) | Solid ink chip for SIMULATED; outlined ink chips for HW-REMOTE and HW-PHYSICAL | Maximum salience for simulated data without implying a status |

All values and contrast proofs: [design-system.md](design-system.md).

## Iconography
Lucide outline icons, 1.5–2 px stroke, 16/20/24 px; always paired with text for status. Status icons: `circle-check` free, `circle-dot` occupied, `calendar-clock` reserved/booked, `hourglass` awaiting check-in, `circle-help` unknown, `flask-conical` simulated, `wifi-off` disconnected, `leaf` Eco mode, `sprout` EcoPoints, `volume-1` quiet zone, `package-search` potential forgotten item. Avoid: `eye`, `camera`, `scan-face`, `user-search`, `cctv`, person silhouettes for occupancy.

## Imagery rules
- No photos of people, no cameras, radars, "eye" or scanning visuals, no heat-map blobs over people.
- Illustrations only in empty states, as small monochrome line icons. No stock photography, no decorative gradients, no 3D.
- Floor views are schematic (rectangles with room names), not photos.
- Charts: flat, direct labels, bars start at zero, semantic colours only.

## Voice and copy
Short, plain, specific, friendly. Say what happened and what to do next.
- Prefer "Orion is free until 14:00" over "Availability: TRUE".
- Presence wording: "Occupied" / "Vacant" / "presence detected" — never "person seen", "we watched", "camera".
- Lost & Found: "Potential forgotten item" — never "We saw your phone".
- Gamification: "+15 EcoPoints for releasing Orion early — thanks!"; deductions: "−10 EcoPoints: booking released after no check-in. If this is wrong, appeal." No "penalty!" shouting, no red alarms for points.
- Estimates: "≈ 4 kWh saved today (estimated)".

## Projector / demo considerations
Board mode at 1920×1080: root font scale 125 %, minimum body 20 px, status labels 24 px, 2 px+ borders, light theme, no thin text on tinted backgrounds, SIMULATED chip always visible, a visible clock and "updated n s ago" to prove liveness.
