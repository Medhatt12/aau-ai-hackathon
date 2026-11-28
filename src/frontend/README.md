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

Routes: `/sign-in`, `/` (→ `/rooms`), `/rooms`, `/admin/devices` (FacilityManager; Employees see
"Not permitted" in place), `**` (Page not found).

## Test

```powershell
npm test           # = ng test --watch=false (headless, single run)
```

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
| `src/app/contracts/` | Typed mirror of `rest:spacepulse-api@v1` (A1–A3, R1, D1, ProblemDetails) |
| `src/app/core/auth/` | `AuthService` (session via A3, login/logout), route guards |
| `src/app/core/http/` | API interceptor (JSON POST bodies, 401 → `/sign-in?returnUrl=`, ProblemDetails → `ApiError`) |
| `src/app/core/connection/` | API reachability (`/health/live` ping) for the connection banner |
| `src/app/features/` | Pages: sign-in, rooms, devices (10 s polling of D1), errors |
| `src/app/layout/` | App shell (skip link, header, nav, user block) and connection banner |
| `src/app/shared/` | UI primitives (EvidenceBadge, ConnectionStatus, PageAlert, icons) and time formatting |
