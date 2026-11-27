---
name: 'Angular and TypeScript'
description: 'Conventions for Angular components, services, state, templates, styles and TypeScript.'
applyTo: '**/*.ts, **/*.html, **/*.scss, **/*.css, **/angular.json, **/tsconfig*.json, **/package.json'
---
# Angular / TypeScript conventions

Verify the Angular version in `package.json` and follow the official guide for that version (https://angular.dev). Procedures: `angular-development`, `accessibility`, `real-time-communication` skills.

**TypeScript**
- `strict: true` plus Angular strict template checks. No `any` (use `unknown` + narrowing); no non-null assertions to silence errors.
- Model API payloads as types that mirror the agreed contract; use discriminated unions for state (`loading | loaded | error | disconnected`).

**Naming and organization**
- kebab-case file names; `PascalCase` classes; `camelCase` members; signals named for their value (`rooms`, not `roomsSignal`).
- Feature folders (`features/<feature>/`) with lazy-loaded routes; `shared/ui` for presentational components; `core/` for app-wide singletons (HTTP interceptors, SignalR connection).

**Components**
- Standalone components with `ChangeDetectionStrategy.OnPush`; `input()`/`output()` functions; `inject()` for DI.
- Built-in control flow (`@if`, `@for` with `track`, `@defer`), no business logic in templates.
- Presentational components receive data via inputs; containers handle data access.

**State**
- Signals and `computed()` for synchronous UI state; RxJS for event streams, cancellation and time-based operators; bridge with `toSignal`/`toObservable`.
- `effect()` only for side effects that sync with non-Angular APIs; never to derive state.
- No global state library unless the architect approves a demonstrated need.
- Clean up subscriptions (`takeUntilDestroyed`, `async` pipe, signals).

**HTTP and real-time**
- Typed `HttpClient` services per resource; errors mapped to user-facing states; interceptors for auth and correlation IDs.
- SignalR: one connection service, automatic reconnect, resync via REST snapshot after reconnect, show disconnected/stale indicators.
- No hardcoded mock data in integrated workflows; demo mode must be explicit and labeled in the UI.

**Forms and validation**
- Typed reactive forms (or the forms API selected in the repo); client validation mirrors server rules for UX only; display server problem-details errors.

**Styling and accessibility**
- Tailwind utilities driven by design tokens from `docs/ux/design-system.md`; no ad-hoc hex colors.
- Semantic HTML first; keyboard operable; visible focus; status never conveyed by color alone; respect `prefers-reduced-motion`.

**Testing**
- Component and service tests for logic and states; run `ng lint` (if configured), `ng test`, `ng build`.

**Performance**
- Lazy routes, `@defer` for heavy widgets, `track` in loops, throttle real-time updates rendered per second, watch bundle budgets in `angular.json`.
