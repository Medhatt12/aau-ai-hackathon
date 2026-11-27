---
name: angular-development
description: Procedure for implementing a typed Angular frontend slice - strict TypeScript (no any, discriminated unions, contract-derived HTTP models), standalone components with OnPush, Signals vs RxJS rules, resource/httpResource, Signal Forms or typed reactive forms per repo choice, lazy routes, functional guards/interceptors, loading/empty/error/disconnected states, accessibility, Tailwind with design tokens, and build/test/lint verification. Consolidates TypeScript development. Use when implementing or changing an Angular page, component, service, route, form, HTTP/SignalR client integration or TypeScript model; or when fixing frontend review, QA or UX findings. Not for visual/UX specification (use ui-ux-design) or SignalR protocol design (use real-time-communication).
argument-hint: <task-id or feature/story ID, e.g. ITER-01-T06 or FEAT-014>
---

# Angular and TypeScript Frontend Slice Development

## Purpose

Implement one user-facing capability in Angular that matches the approved UX spec and API contract, with strict typing end to end and every async state handled. It fixes the usual gaps: `any` leaking from HTTP, missing error/disconnected states, signals and observables mixed arbitrarily, and mock data shipped as if it were live. Typical agents: `angular-developer` (owner), `ux-designer` (review), `code-reviewer`, `qa-engineer`.

## When to use

- Building/changing a route, page, component, form, data service, guard or interceptor.
- Wiring the UI to REST endpoints or SignalR events (e.g. SpacePulse live occupancy map).
- Fixing `REV-*`, `UXR-*` or `QA-*` findings in frontend code.

Do not use for:
- Designing screens, flows or states → `ui-ux-design`; tokens/components governance → `design-system`.
- Hub/message design and reconnect semantics → `real-time-communication` (this skill consumes it).
- Accessibility audit procedure → `accessibility`. Code style → `.github/instructions/angular-typescript.instructions.md`.

## Prerequisites

- Work assignment (task ID, allow-list, AC IDs), UX spec `docs/ux/specs/FEAT-###-<slug>.md`, contracts in `docs/architecture/contracts/`.
- Angular version from `package.json`; verify feature stability (Signal Forms, `resource`/`httpResource`, zoneless, default change detection) in the official docs **for that version** before using an API. Baseline: [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- Missing UX spec or contract: inspect existing screens/APIs, record assumptions; if the gap affects user-visible behavior or a contract, report `BLOCKED` (ux-designer/architect decide).

## Procedure

1. **Types first.** Generate models from the OpenAPI contract if the repo has a generator; otherwise hand-write them in a feature `models` file mirroring the contract exactly (name, nullability, enum values). Represent variants as discriminated unions (`{ kind: 'occupied'; since: string } | { kind: 'free' } | { kind: 'unknown'; lastSeen?: string }`) and switch exhaustively with a `never` check. No `any`; use `unknown` + narrowing at boundaries.
2. **Route.** Add a lazy route (`loadComponent`/`loadChildren`) with functional guards (`CanActivateFn`) and resolvers only if the spec requires pre-loading.
3. **Data access service.** One `@Injectable({ providedIn: 'root' })` (or repo-equivalent) per backend resource. Use `HttpClient` with typed responses; cross-cutting concerns (auth header, correlation ID, error mapping) go in functional interceptors (`HttpInterceptorFn`), not per call.
4. **Choose the reactive primitive** with this rule:
   - Synchronous UI state and derived values → `signal`, `computed`, `input()`, `output()`, `model()`.
   - Request-per-parameter reads → `resource`/`httpResource` (if stable in the repo's version) exposing `value`, `isLoading`, `error`.
   - Event streams, cancellation, debounce, retry, SignalR events, combining sources over time → RxJS; bridge to the template with `toSignal` (supply `initialValue`) and clean up with `takeUntilDestroyed`.
   - `effect` only for side effects outward (logging, storage, imperative DOM/3rd-party APIs) — never to copy one signal into another (use `computed`/`linkedSignal`).
5. **Component.** Standalone, `ChangeDetectionStrategy.OnPush` (explicit even if default), smart container + presentational children. Template uses built-in control flow (`@if`, `@for` with `track`, `@switch`).
6. **All states.** Implement loading (skeleton, no layout shift), empty (explains why + next action), error (human message + retry; ProblemDetails `title` mapped to copy), and for live data **disconnected/stale** (last-updated time, visual "unknown", never silently showing last value as current).
7. **Forms.** Use the repo's chosen approach (Signal Forms or typed reactive forms; never untyped `FormGroup`). Mirror server validation; show server `ValidationProblem` errors on the matching fields; disable submit while pending; prevent double submit.
8. **Styling.** Tailwind utilities that reference design tokens (theme/CSS variables) only; no raw hex values or arbitrary spacing unless the token is missing (then request it from `ux-designer`).
9. **Accessibility.** Semantic elements, labels, focus management on route change/dialog, non-color status cues, live region for important real-time changes (see `accessibility`).
10. **No hidden mocks.** Integrated workflows call real APIs. Demo/fixture data is allowed only behind an explicit, visibly labeled demo mode or simulator source flag.
11. **Tests.** Component tests for each state and AC; service tests with `HttpTestingController`; pure functions (formatters, reducers) unit-tested.
12. **Verify** (see Verification) and write the completion report.

## Engineering checklist

- [ ] `strict` TS on; no `any`, no non-null `!` on server data, no `@ts-ignore`.
- [ ] Models match the contract ID version; unions switched exhaustively.
- [ ] Components standalone + OnPush; `@for` has `track`; no manual `subscribe` without `takeUntilDestroyed`.
- [ ] No `effect` that writes signals derived from other signals.
- [ ] Loading, empty, error and (for live data) disconnected/stale states visible and tested.
- [ ] Only design-token classes/variables; no hardcoded colors.
- [ ] No mock data outside a labeled demo mode.
- [ ] Route lazy-loaded; guards/interceptors functional.
- [ ] Build, tests and lint pass with zero new warnings.

## Common mistakes

- **`http.get<any>()` then casting in the template** → type the response from the contract and narrow `unknown`.
- **Showing the last received occupancy after the socket drops** → switch to stale/unknown with timestamp.
- **`effect(() => this.total.set(a() + b()))`** → `total = computed(() => a() + b())`.
- **Nested `subscribe` for dependent requests** → `switchMap` (cancels stale requests) or chained resources.
- **Spinner replaces the whole page on refresh** → keep previous data, show inline refresh indicator.
- **Mapping errors with `alert()`/console only** → render the error state with retry.
- **Copying API DTOs into component state and mutating them** → immutable updates via `signal.update`.

## Output contract

- Code and tests inside the allow-list only; new tokens or components requested from `ux-designer`, not invented.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md): status `READY_FOR_REVIEW`/`BLOCKED`, files, actual commands and results, AC status per AC ID, screenshots of each state (paths) for UX review, assumptions.

## Verification

```bash
npx ng build
npx ng test --watch=false
npx ng lint
```

(Use the repo's npm scripts if defined.) Run the app against the real backend (or the labeled simulator), capture screenshots of loading/empty/error/disconnected states, and run automated accessibility checks per `accessibility`. Reviewers check criteria in [quality-gates.md](../../../docs/engineering/quality-gates.md).

## References

- Angular: https://angular.dev/
- Signals: https://angular.dev/guide/signals
- Routing: https://angular.dev/guide/routing
- Forms: https://angular.dev/guide/forms
- HTTP client: https://angular.dev/guide/http
- RxJS: https://rxjs.dev/
- TypeScript: https://www.typescriptlang.org/docs/
- Tailwind CSS: https://tailwindcss.com/docs
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [engineering-standards.md](../../../docs/engineering/engineering-standards.md), [quality-gates.md](../../../docs/engineering/quality-gates.md)
