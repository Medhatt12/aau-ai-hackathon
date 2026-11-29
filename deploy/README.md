# deploy/ — SpacePulse local stack (Podman)

Owner: devops-engineer. Runtime: Podman 5.x + podman-compose ([ADR-0002](../docs/architecture/decisions/ADR-0002-podman-container-runtime.md)).
Status: **full stack** (ITER-00-T05b): `broker` → `backend` → `frontend` (nginx), `broker` → `simulator`.

| Path | Purpose |
|---|---|
| `compose.yaml` | Compose project `spacepulse`: services `broker`, `backend`, `frontend`, `simulator`; volumes `broker-data`, `backend-data`; network `spacepulse` (fixed subnet `10.89.10.0/24`) |
| `backend.Containerfile` | .NET 10 SDK → `aspnet:10.0` (both digest-pinned), `restore --locked-mode`, runs as `$APP_UID`, SQLite on `/data`. Restore layer copies each **production** csproj + `packages.lock.json` explicitly (ARCH-DEC-ITER01-9): BuildingBlocks, Identity, Rooms, DeviceIntegration, Occupancy (ITER-02), Bookings, Host — add a line for every new module |
| `frontend.Containerfile` | `node:24.22.3-slim` (`npm ci`, `ng build`) → `nginx-unprivileged:1.29.8-alpine` (both digest-pinned), port 8080 |
| `simulator.Containerfile` | `python:3.14-slim` (digest-pinned), uid 10001, schemas copied to `/app/schemas`, all bundled scenarios to `/app/scenarios` (`SIM_SCENARIO_DIR`); FEAT-014 control panel (static files = package data) on port 8090 (`EXPOSE`); runtime deps only — **no** ultralytics/opencv/torch (SR-PNL-09) |
| `nginx/default.conf.template` | SPA fallback + reverse proxy (`/api/`, `/hubs/` WebSocket, exactly `/health/live` + `/health/ready`) and security headers; rendered at container start (resolver from `/etc/resolv.conf`) |
| `mosquitto/mosquitto.conf` | Broker config: listener 1883, `allow_anonymous false`, `use_username_as_clientid true`, passwd/acl from `/mosquitto/generated`, persistence, stdout logging, limits |
| `mosquitto/acl.template` | ACL (no secrets): device `%u` patterns, `spacepulse-backend`, `spacepulse-health` (`$SYS/broker/uptime` read only) |
| `mosquitto/devices.txt` | MQTT device users (= deviceIds from [seed-data.md](../docs/architecture/seed-data.md)) |
| `mosquitto/generate-credentials.sh` | Broker entrypoint: builds `passwd` + `acl` **inside the container** on a tmpfs, fails fast on any empty password, then `exec mosquitto` |
| `scripts/start.(ps1\|sh)` | **Single start command**: check image pins, build images, `up -d`, wait until all 4 containers are healthy (90 s), print the app URL and the control-panel URL |
| `scripts/check-image-pins.(ps1\|sh)` | Fails (exit 1) if any external image in `deploy/*.Containerfile` (`FROM`, `ARG *_IMAGE=`, `COPY --from=`) or `compose.yaml` (`image:`) lacks `@sha256:<digest>` (SEC-REQ-24); run first by `start` |
| `scripts/stop.(ps1\|sh)` | `down` (keeps volumes; `-Volumes` / `-v` deletes them) |
| `scripts/new-env.(ps1\|sh)` | Create `.env` from `.env.example` with random 32-char passwords and a 48-char `CAMERA_BRIDGE_TOKEN` (never printed) |
| `scripts/wait-healthy.(ps1\|sh)` | Poll container health (and optional URLs) until healthy or timeout (default 90 s) |
| `scripts/acl-smoke.(ps1\|sh)` + `acl-smoke-inner.sh` | Automated broker ACL smoke test (SEC-REQ-13), incl. cmd/ack path negatives + controls (SEC-I4-01) |
| `../.containerignore` | Allow-list build context (repo root): only `src/{backend,frontend,simulator}`, contract schemas, `deploy/nginx`; never `.env*`, `.git`, `bin/obj/node_modules/dist` |

Setup, start/stop and demo run steps are kept out of the repository (local, git-ignored documentation).

## Names created

| Kind | Name |
|---|---|
| Containers | `spacepulse_broker_1`, `spacepulse_backend_1`, `spacepulse_frontend_1`, `spacepulse_simulator_1` |
| Images | `localhost/spacepulse-backend:dev`, `localhost/spacepulse-frontend:dev`, `localhost/spacepulse-simulator:dev` |
| Volumes | `spacepulse_broker-data` (`/mosquitto/data`), `spacepulse_backend-data` (`/data/spacepulse.db`) |
| Network | `spacepulse_spacepulse`, subnet `10.89.10.0/24` (DNS: `broker`, `backend`, `frontend`, `simulator`) |

If a `spacepulse_spacepulse` network from an older version exists with a different subnet, remove it once
(`stop`, then `podman network rm spacepulse_spacepulse`); podman-compose does not recreate existing networks.

## Security notes

- **Forwarded headers (SEC-02 / CR-09):** nginx **overwrites** `X-Forwarded-For` with `$remote_addr` (never appends)
  and sets `X-Forwarded-Proto`. The backend runs with `SpacePulse__Security__TrustForwardedHeaders=true` and trusts
  them only from `SpacePulse__Security__KnownProxyNetworks__0=10.89.10.0/24` — keep it equal to the network subnet.
- nginx passes `Host` and the browser `Origin` unchanged (backend CSRF check against `AllowedOrigin`). Headers:
  `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin`, `X-Frame-Options: DENY` and a strict same-origin
  CSP (SEC-REQ-22 / SEC-08): `default-src 'self'; script-src 'self'; style-src 'self'; connect-src 'self';
  img-src 'self' data:; font-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'`.
  No `'unsafe-inline'` is needed: the production build disables critical-CSS inlining
  (`src/frontend/angular.json` → `optimization.styles.inlineCritical: false`; otherwise index.html gets an inline
  `onload` handler), the app has no component styles (no injected `<style>`), and CSSOM writes
  (`element.style.setProperty`) are not subject to CSP. `connect-src 'self'` covers same-origin `ws:`/`wss:` (CSP
  Level 3) for SignalR. **Frontend rule (CR-T07-02):** no component `styles`/`styleUrl(s)` (Angular would inject
  `<style>` tags at runtime) and no static `style="…"` attributes or `[attr.style]` bindings (inline style attributes
  are blocked too); use CSS classes from the global stylesheet or `[style.prop]` / `[ngStyle]` bindings (CSSOM, allowed).
  If that is ever unavoidable, add a nonce (`ngCspNonce`) rather than `style-src 'unsafe-inline'`.
  `tests/e2e/api-checks.ps1` asserts the CSP header (`script-src 'self'`, `object-src 'none'`, no `unsafe-`) on `/` and
  on the proxied `/api/v1/auth/me`. **SignalR hub (ITER-02, SR-RT-10):** `/hubs/` is proxied with WebSocket upgrade
  (`proxy_read_timeout 1h`, `proxy_buffering off`), WebSockets only, no `add_header` in that location (so the
  server-level security headers incl. CSP stay on hub responses), and `connect-src 'self'` is **not** widened — it
  already covers same-origin `ws:`. The backend checks `Origin == SpacePulse:Security:AllowedOrigin` on **every**
  `/hubs/` request (compose passes `SPACEPULSE_ALLOWED_ORIGIN`, default `http://localhost:8080`). `api-checks.ps1`
  verifies: upgrade without cookie ⇒ 401 (+ CSP), foreign/no Origin ⇒ 403, session + same Origin ⇒ 101, anonymous
  negotiate ⇒ 401 (`-SkipHub` skips these against a pre-ITER-02 backend). Under `/health` only
  `live` and `ready` are proxied. All `proxy_set_header` lines are at server level (nginx drops inherited ones if a
  location sets any).
- All containers run non-root with `cap_drop: [ALL]` and `no-new-privileges`; broker, simulator and frontend also
  `read_only` (SEC-10). Frontend tmpfs: `/etc/nginx/conf.d` (entrypoint renders the template there),
  `/var/cache/nginx`, `/tmp` (pid + proxy temp files), all mounted `noexec` (plus Podman's default `nosuid,nodev`);
  `/var/run` is not written by nginx-unprivileged. The stock `50x.html` is removed from the frontend image.
  The broker and frontend tmpfs use the Podman option `U` (chown to the container user on every start) — without it the
  tmpfs comes back root-owned after `podman start` and the non-root process fails. Podman-specific (Docker rejects `U`).
- Simulator control panel (FEAT-014): fixed `127.0.0.1:8090` publish, no variable, no nginx route (SR-PNL-01), no login
  (scoped SEC-REQ-26 exception, demo only). `CAMERA_BRIDGE_TOKEN` is passed to the simulator container only and,
  like all secrets, is visible via `podman inspect` to the local Podman user.
- MQTT broker port is published on **127.0.0.1 only**. For the E84 kit on the *isolated* demo LAN set
  `MQTT_HOST_BIND=0.0.0.0` and recreate — plain MQTT, accepted demo risk (DEC-012); rotate device passwords afterwards.
- Limitation: secrets are container environment variables, visible via `podman inspect` to the local Podman user.
  Podman secrets are the upgrade path.
- Base images (SEC-REQ-24 / SEC-09): every external image is pinned as `tag@sha256:<multi-arch index digest>`
  (resolved 2026-11-28 with `podman manifest inspect`): mosquitto 2.1.4, nginx-unprivileged 1.29.8-alpine,
  node 24.22.3-slim, dotnet sdk 10.0.404 / aspnet 10.0.15, python 3.14.10-slim. The tag is informational; the digest
  wins. To update: `podman pull <image:tag>`, `podman image inspect --format '{{json .RepoDigests}}' <image:tag>`,
  pick the digest for which `podman manifest inspect <repo>@<digest>` shows a `manifests` list, update the file and
  rebuild. `localhost/spacepulse-*:dev` are locally built, not pulled. No exceptions. **Enforced** by
  `deploy/scripts/check-image-pins.ps1` (sh: `check-image-pins.sh`), which `start` runs first and which aborts the
  start (exit 1) listing every `UNPINNED`/`UNRESOLVED` reference. Run it standalone after editing any image reference:
  `pwsh deploy/scripts/check-image-pins.ps1` (optionally `-Path <file>…`). A `FROM ${X_IMAGE}` is accepted only if
  `ARG X_IMAGE=<pinned default>` exists; `--build-arg` overrides at build time are not checked.
- Adding a device: `docs/architecture/seed-data.md`, `mosquitto/devices.txt`, `compose.yaml` (`x-device-passwords`),
  `.env.example`, `scripts/start.*` (required list), then re-run `new-env` and recreate the stack.

## Logs and retention (US-001-AC6)

- All services log to stdout only; read with `podman logs --tail 300 <container>`. Verified: no demo e-mails,
  display names or passwords in the logs of any container after logins.
- Every service uses the shared `x-logging` anchor: driver `json-file` (Podman alias of `k8s-file`), `max-size: 10m`.
  Podman **ignores `max-file`** (kept for Docker compatibility) and bounds the log by truncating at `max-size`.
- Logs are removed with the containers (`stop`). Recreate the demo stack **at least every 7 days**.
