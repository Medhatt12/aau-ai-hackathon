# SpacePulse frontend (Angular SPA)

Angular 22 standalone SPA (Signals, OnPush, strict TypeScript) styled with Tailwind CSS 4 using the
design-system tokens in `src/styles/tokens.css` (see `docs/ux/design-system.md`). Unit tests run on
Vitest (Angular CLI `@angular/build:unit-test`, jsdom, headless).

## Prerequisites

- **Node.js 24 LTS** (pinned in `.nvmrc`: `24.22.3`; `package.json` `engines`: `>=24.22.3 <25`, npm `>=11.19.1`).
  Node 23 is not supported (ADR-0008).

```powershell
nvm use            # or put Node 24 first on PATH
node -v            # v24.x
```

On the shared dev machine Node 24 is installed (not as the default) at
`%LOCALAPPDATA%\node-lts\node-v24.22.3-win-x64`; prepend it to `PATH` in each shell:

```powershell
$env:PATH = "$env:LOCALAPPDATA\node-lts\node-v24.22.3-win-x64;$env:PATH"
node -v            # v24.22.3
```

## Install

```powershell
cd src/frontend
npm ci             # uses the committed package-lock.json
```

## Run (development)

```powershell
npm start          # ng serve → http://localhost:4200
```

`proxy.conf.json` forwards `/api/**` and `/health/**` to the backend at `http://localhost:5080`
(`changeOrigin: false`, so the backend sees the browser's `Host`/`Origin` as required by the
ADR-0007 origin/CSRF check). Start the backend first; without it the app shows the
"Can't reach SpacePulse" banner (no mock data is used).

The backend's origin check (ADR-0007 CSRF rule, and the hub's WebSocket origin check) only accepts its configured
origin, so for `ng serve` start the backend with the dev-server origin allowed (ARCH-DEC-ITER02-32, design
feat-003-004 §13):

```powershell
$env:SpacePulse__Security__AllowedOrigin = "http://localhost:4200"   # = SpacePulse:Security:AllowedOrigin
```

(or set it in the backend's `appsettings.Development.json`; never in compose/production config). Without it,
state-changing calls (sign-in, booking) and the live-updates hub connection are rejected with 403
`request.origin-invalid`. `proxy.conf.json` also forwards `/hubs/**` with `ws: true` for the SignalR WebSocket.

Routes: `/sign-in`, `/` (→ `/rooms`), `/rooms` (Find a room: search, results, booking dialog;
`?date=YYYY-MM-DD&start=HH:mm&end=HH:mm&people=n`), `/rooms/:roomId?date=` (room day schedule; FacilityManager
cancel with reason), `/bookings` (My bookings: Upcoming / Past 7 days, cancel), `/admin/devices` (FacilityManager;
Employees see "Not permitted" in place), `**` (Page not found).

All times are shown and entered in **Europe/Vienna** (constant `ORG_TIME_ZONE` in
`src/app/shared/time/org-time.ts`, `Intl`-based and DST-safe) regardless of the browser zone; requests use UTC
(`…Z`). Client-side booking validation mirrors BR-003/004/005 for UX only — the API stays authoritative and its
`detail` is shown verbatim for `booking.*` problem codes.

CSP: no component `styles`, inline `<style>` or `[style]` bindings — use Tailwind classes; the few global rules
(dialog backdrop/motion) live in `src/styles.css`. User text (titles, reasons, names) is rendered only via
interpolation (SR-BKG-14).

## Test

```powershell
npm test           # = ng test --watch=false (headless, single run)
```

`vitest-base.config.mts` (wired via `angular.json` → `test.options.runnerConfig`) raises the per-test timeout to
20 s: the first test of each spec file pays a one-off ~1 s cold start (jsdom + first Angular render) that grows
to 3–5 s when the full suite runs in parallel on a busy machine. No test relies on the timeout firing.

## Build (production)

```powershell
npm run build      # = ng build (production is the default configuration)
```

Output: **`src/frontend/dist/spacepulse/browser/`** — static files (`index.html`, hashed JS/CSS,
`favicon.ico`). Serve them with nginx (or any static server) using an SPA fallback so deep links
such as `/admin/devices` load `index.html`, and proxy `/api` and `/health` to the backend:

```nginx
location / {
  root /usr/share/nginx/html;
  try_files $uri $uri/ /index.html;
}
location /api/    { proxy_pass http://backend:8080; }
location /health/ { proxy_pass http://backend:8080; }
```

(`backend:8080` is illustrative — the deployment owner defines the real upstream.)

## Structure

| Path | Purpose |
|---|---|
| `src/app/contracts/` | Typed mirror of `rest:spacepulse-api@v1` (A1–A3, R1–R3, B1–B4, D1, ProblemDetails) |
| `src/app/core/auth/` | `AuthService` (session via A3, login/logout), route guards |
| `src/app/core/http/` | API interceptor (JSON POST bodies, 401 → `/sign-in?returnUrl=`, ProblemDetails → `ApiError`) |
| `src/app/core/connection/` | API reachability (`/health/live` ping) for the connection banner |
| `src/app/features/` | Pages: sign-in, rooms (Find a room + BookingDialog, room schedule), bookings (My bookings + cancel dialog), devices (10 s polling of D1), errors |
| `src/app/layout/` | App shell (skip link, header, nav, user block) and connection banner |
| `src/app/shared/` | UI primitives (ModalDialog, EvidenceBadge, ConnectionStatus, PageAlert, icons, button classes) and time formatting (`org-time.ts`) |
| `src/app/testing/` | Test providers/helpers and booking fixtures (seed rooms, contract-shaped bookings) |
