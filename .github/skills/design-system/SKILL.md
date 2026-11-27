---
name: design-system
description: Procedure for defining and governing a design system - design tokens (color, typography, spacing, radius, elevation, motion, breakpoints) as a single source mapped to Tailwind theme and CSS variables, semantic color roles including status colors for live occupancy (free/occupied/reserved/unknown, where unknown is never shown as free), dark mode, component inventory with variants, states and accessibility specs, naming conventions, and governance for adding or changing components. Use when creating or updating docs/ux/design-system.md, adding a token or component, theming Tailwind, introducing dark mode, or when reviews find hardcoded colors, inconsistent components or ambiguous status visuals. Not for feature screen design (use ui-ux-design).
argument-hint: <token or component name, or "init">
---

# Design System

## Purpose

Give every screen one visual language from a single token source, so design and code cannot drift and status meaning is unambiguous. It defines how tokens flow into Tailwind/CSS variables and how components are specified and added. Typical agents: `ux-designer` (owner), `angular-developer` (implements tokens/components), `code-reviewer`.

## When to use

- Bootstrapping the system (`init`) or adding/changing tokens, themes or components.
- A feature needs a component or status color that does not exist.
- Findings about hardcoded values, duplicate components, poor contrast or confusing status colors.

Do not use for:
- Screen flows and states for a feature → `ui-ux-design`.
- Full accessibility audit → `accessibility` (this skill sets accessible defaults).

## Prerequisites

- Existing `docs/ux/design-system.md` and the frontend's Tailwind/CSS setup (check the Tailwind major version in the repo: configuration differs between CSS-first `@theme` and JS config — use the documented approach for that version).
- Brand constraints. Optional organization design system (e.g. Infineon Design System via its MCP server): verify it is configured and query its foundations/components before deriving tokens; if unavailable, record "not verified" and proceed with repository tokens.
- Missing brand input: propose a neutral palette, record as an assumption for human/product-owner confirmation.

## Procedure

1. **Token tiers.** Define *primitive* tokens (raw palette, scale steps) and *semantic* tokens (roles) — components use only semantic tokens. Categories: color, typography (family, size/line-height scale, weight), spacing scale, radius, border width, elevation/shadow, motion (duration, easing), z-index, breakpoints.
2. **Single source.** Tokens live in one file in the frontend (CSS custom properties, exposed to Tailwind via its theme mechanism). Docs list the same names; no second hand-maintained copy of values in code.
3. **Semantic color roles.** `surface`, `surface-muted`, `text`, `text-muted`, `border`, `primary`, `on-primary`, `focus-ring`, `success`, `warning`, `danger`, `info`, each with `on-*` foreground. Verify contrast for every foreground/background pair: 4.5:1 text, 3:1 large text, UI components and focus indicators.
4. **Status roles for live data.** Define `status-free`, `status-occupied`, `status-reserved`, `status-unknown`/`status-stale` (example: room occupancy). Rules: each status pairs color **plus** icon and text label; `unknown` uses a visually distinct treatment (e.g. neutral + hatch/dashed outline + "Unknown" label) and never shares hue with `free`; stale data adds a timestamp. Keep colors distinguishable for common color-vision deficiencies (check with a simulator).
5. **Dark mode.** Semantic tokens get light and dark values; switch via class or `prefers-color-scheme` per repo choice; re-verify all contrast pairs in dark. Kiosk/display may use a dedicated high-contrast theme.
6. **Typography and spacing.** A limited modular scale; minimum body size for readability; display/kiosk sizes for distance reading; spacing on a consistent base step.
7. **Motion tokens.** Short/medium/long durations and standard easings; each has a reduced-motion alternative.
8. **Component inventory.** Table: name, purpose, variants, sizes, states (default, hover, focus-visible, active, disabled, loading, error, selected), accessibility contract (role, keyboard, labels, target size ≥ 24×24 CSS px), tokens used, implementation path. Start with what features need: button, input, select, dialog, toast, card, badge/status pill, tabs, table, skeleton, empty state, error state, connection indicator.
9. **Naming.** Tokens `category-role-variant` (e.g. `color-status-unknown`, `space-4`); components by purpose, not appearance (`StatusBadge`, not `GreenPill`).
10. **Governance.** New/changed token or component: request (need, feature ID, why existing ones don't fit) → `ux-designer` decision → doc update → `angular-developer` implementation → `ux-review`. Deprecate before removal; list deprecated items with replacement.
11. **Update `docs/ux/design-system.md`** and inform developers via the completion report.

## Engineering checklist

- [ ] Primitive and semantic tiers defined; components reference semantic tokens only.
- [ ] One token source in code; docs names match code names.
- [ ] Every fg/bg pair meets contrast in light and dark themes (values recorded).
- [ ] Status roles each have color + icon + label; `unknown` distinct from `free`.
- [ ] Every component lists all states incl. focus-visible and disabled, and its keyboard behavior.
- [ ] Motion tokens have reduced-motion fallbacks.
- [ ] Governance steps and deprecation list present.
- [ ] Code search finds no raw hex/rgb values in feature components.

## Common mistakes

- **Components using primitive tokens (`blue-500`)** → re-theming breaks; use semantic roles.
- **Status shown by color alone** → add icon and text.
- **Unknown sensor state rendered gray-green or as free** → misleading; distinct pattern and label.
- **Dark mode by inverting colors** → contrast failures; define dark values per role and verify.
- **Adding a one-off variant inside a feature** → go through governance or reuse an existing variant.
- **Tokens duplicated in Tailwind config and CSS with different values** → single source.

## Output contract

- `docs/ux/design-system.md` (written only by `ux-designer`): token tables (name, light value, dark value, usage), contrast results, status semantics, component inventory and specs, naming rules, governance, deprecations, changelog entry.
- Token implementation file(s) and components in the frontend are delivered by `angular-developer` per this spec.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md).

## Verification

- Contrast check of every documented pair (tool output or calculated ratios recorded in the doc).
- Search the frontend source for hex/rgb literals and arbitrary Tailwind values outside the token file; result must be empty or justified.
- Render a token/component showcase page (or Storybook if present) in light, dark and reduced-motion; screenshot evidence.
- Color-vision deficiency simulation of status colors (browser devtools rendering emulation).

## References

- Tailwind CSS theme: https://tailwindcss.com/docs/theme
- Tailwind dark mode: https://tailwindcss.com/docs/dark-mode
- MDN CSS custom properties: https://developer.mozilla.org/docs/Web/CSS/Using_CSS_custom_properties
- WCAG 2.2 (1.4.3, 1.4.11, 1.4.1, 2.5.8): https://www.w3.org/TR/WCAG22/
- Design Tokens Community Group: https://www.designtokens.org/
- Repository: [ux-specification.md](../../../docs/templates/ux-specification.md), [engineering-standards.md](../../../docs/engineering/engineering-standards.md)
