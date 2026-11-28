# ADR-0007: Demo authentication — seeded users, env credentials, cookie session

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect, security-engineer (human confirms DEC-003/DEC-004) |
| Related | BR-001, BR-002, DEC-003, DEC-004, [security-boundaries.md](../security-boundaries.md) |

## Context
Roles Employee/FacilityManager must be enforced server-side; SSO and registration are out of scope; no secrets in the repo. SPA and API are same-origin through nginx; SignalR must be authenticated.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Seeded users, passwords from env, ASP.NET Core cookie auth (chosen) | Minimal code; HttpOnly cookie not readable by JS; works for SignalR WebSockets same-origin | Needs CSRF mitigation |
| B. Same users + self-issued JWT bearer | Stateless | Token storage in browser, query-string token for WebSockets, signing-key management |
| C. ASP.NET Core Identity full stack | Complete | Overkill (registration, reset, UI) |
| D. External IdP (Keycloak/Entra) | Real SSO | New infrastructure, setup time |

## Decision
Adopt **DEC-003** (single organization; every row that needs it carries `OrganizationId` with a single seeded value — seam only, no tenant filtering logic) and **DEC-004**.
- Users seeded from configuration `SpacePulse:DemoUsers:{i}:{Email,DisplayName,Role,Password}`, supplied via env vars / `.env` (git-ignored; `.env.example` committed without values). Passwords hashed at seed with `PasswordHasher<T>`; app refuses to start if a configured user has no password.
- `POST /api/v1/auth/login` issues cookie `__Host-spacepulse` (HttpOnly, Secure when HTTPS — *clarified 2026-11-27: always Secure, see revision note below*, SameSite=Strict, sliding 8 h). Role claim `role`.
- Policies `Employee` (any signed-in) and `FacilityManager`; resource checks (owner or FM) in Bookings/Rewards use cases.
- CSRF (security review F-03, ruling b): SameSite=Strict cookie **plus** one global endpoint filter on every state-changing request (POST/PUT/PATCH/DELETE, incl. login, logout, check-in, release) that rejects with 415 `request.json-required` unless `Content-Type: application/json` (body-less actions send `{}`), and with 403 `request.origin-invalid` unless `Origin` equals the configured app origin (`SpacePulse:Security:AllowedOrigin`). The same Origin check applies to SignalR negotiate and WebSocket connect on `/hubs/*`. No CORS policy registered; no state-changing GET endpoints. Fallback if any endpoint cannot be covered: ASP.NET Core antiforgery tokens.
- Login rate limit 5/min per IP (ASP.NET Core rate limiter).

## Consequences
- Positive: real authN/authZ with ~1 h effort; SignalR auth free.
- Negative: not production-grade identity; replace via new ADR.

## Verification
Integration tests: unauthenticated → 401; Employee on FM endpoint → 403; Ben checking in Emma's booking → 403 (US-012-AC3); CSRF tests per state-changing endpoint: missing/other Content-Type → 415, foreign/missing Origin → 403, hub negotiate with foreign Origin → 403; architecture test: no `MapGet` handler mutates state (review checklist); secret scan in CI finds no credentials.

## Revision note — 2026-11-27 (ITER-00-A1, clarification; decision unchanged)
Problem: the `__Host-` prefix requires the `Secure` attribute, but the demo stack is served over plain `http://localhost:8080`; "Secure when HTTPS" would make the browser reject the cookie.

| Item | Ruling |
|---|---|
| Cookie | Name `__Host-spacepulse`, `Path=/`, no `Domain`, HttpOnly, SameSite=Strict, **`Secure` always** (`CookieSecurePolicy.Always`) in every environment. Chromium-based browsers and Firefox treat `http://localhost` as a potentially trustworthy origin and accept `Secure`/`__Host-` cookies there (browser behaviour UNVERIFIED offline — verify in ITER-00-T09 with the demo browser; Safari is not a supported demo browser). |
| Fallback (only if the demo browser rejects it) | `SpacePulse:Security:InsecureDevCookie=true` (default `false`, honoured **only** when `ASPNETCORE_ENVIRONMENT=Development`; startup fails otherwise) switches to name `spacepulse`, `Secure` off. Not used unless T09 proves it necessary. |
| Allowed origin | `SpacePulse:Security:AllowedOrigin` — **required**, validated at startup (absolute origin, no path/trailing slash). Compose/`.env.example` default `http://localhost:8080`; LAN-HTTPS demo sets e.g. `https://<host>:8443`. Exact string compare with the `Origin` header. |
| HTTPS redirection / HSTS | Not enabled in the backend (nginx terminates; plain HTTP on localhost per security-boundaries §1). |
| Integration tests | `WebApplicationFactory` client with `BaseAddress = https://localhost` (so the cookie container stores/sends the `Secure` cookie) and `HandleCookies = true`; tests configure `SpacePulse:Security:AllowedOrigin = https://localhost` and send `Origin: https://localhost` on state-changing requests. |
