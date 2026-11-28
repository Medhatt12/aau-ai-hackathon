# deploy/ — SpacePulse local stack (Podman)

Owner: devops-engineer. Runtime: Podman 5.x + podman-compose ([ADR-0002](../docs/architecture/decisions/ADR-0002-podman-container-runtime.md)).
Status: **full stack** (ITER-00-T05b): `broker` → `backend` → `frontend` (nginx), `broker` → `simulator`.

| Path | Purpose |
|---|---|
| `compose.yaml` | Compose project `spacepulse`: services `broker`, `backend`, `frontend`, `simulator`; volumes `broker-data`, `backend-data`; network `spacepulse` (fixed subnet `10.89.10.0/24`) |
| `backend.Containerfile` | .NET 10 SDK → `aspnet:10.0` (both digest-pinned), `restore --locked-mode`, runs as `$APP_UID`, SQLite on `/data`. Restore layer copies each **production** csproj + `packages.lock.json` explicitly (ARCH-DEC-ITER01-9): BuildingBlocks, Identity, Rooms, DeviceIntegration, Occupancy (ITER-02), Bookings, Host — add a line for every new module |
| `frontend.Containerfile` | `node:24.22.3-slim` (`npm ci`, `ng build`) → `nginx-unprivileged:1.29.8-alpine` (both digest-pinned), port 8080 |
| `simulator.Containerfile` | `python:3.14-slim` (digest-pinned), uid 10001, schemas copied to `/app/schemas`, all bundled scenarios to `/app/scenarios` (`SIM_SCENARIO_DIR`) |
| `nginx/default.conf.template` | SPA fallback + reverse proxy (`/api/`, `/hubs/` WebSocket, exactly `/health/live` + `/health/ready`) and security headers; rendered at container start (resolver from `/etc/resolv.conf`) |
| `mosquitto/mosquitto.conf` | Broker config: listener 1883, `allow_anonymous false`, `use_username_as_clientid true`, passwd/acl from `/mosquitto/generated`, persistence, stdout logging, limits |
| `mosquitto/acl.template` | ACL (no secrets): device `%u` patterns, `spacepulse-backend`, `spacepulse-health` (`$SYS/broker/uptime` read only) |
| `mosquitto/devices.txt` | MQTT device users (= deviceIds from [seed-data.md](../docs/architecture/seed-data.md)) |
| `mosquitto/generate-credentials.sh` | Broker entrypoint: builds `passwd` + `acl` **inside the container** on a tmpfs, fails fast on any empty password, then `exec mosquitto` |
| `scripts/start.(ps1\|sh)` | **Single start command**: check image pins, build images, `up -d`, wait until all 4 containers are healthy (90 s), print the URL |
| `scripts/check-image-pins.(ps1\|sh)` | Fails (exit 1) if any external image in `deploy/*.Containerfile` (`FROM`, `ARG *_IMAGE=`, `COPY --from=`) or `compose.yaml` (`image:`) lacks `@sha256:<digest>` (SEC-REQ-24); run first by `start` |
| `scripts/stop.(ps1\|sh)` | `down` (keeps volumes; `-Volumes` / `-v` deletes them) |
| `scripts/new-env.(ps1\|sh)` | Create `.env` from `.env.example` with random 32-char passwords (never printed) |
| `scripts/wait-healthy.(ps1\|sh)` | Poll container health (and optional URLs) until healthy or timeout (default 90 s) |
| `scripts/acl-smoke.(ps1\|sh)` + `acl-smoke-inner.sh` | Automated broker ACL smoke test (SEC-REQ-13) |
| `../.containerignore` | Allow-list build context (repo root): only `src/{backend,frontend,simulator}`, contract schemas, `deploy/nginx`; never `.env*`, `.git`, `bin/obj/node_modules/dist` |

## Prerequisites

- Podman 5.x with a running machine (`podman machine start`). Recommended machine memory **4 GiB** (TR-02; the first
  backend/frontend build is the memory peak): `podman machine stop; podman machine set --memory 4096; podman machine start`.
- podman-compose 1.6+ (`pip install podman-compose`). The PowerShell scripts find it on `PATH` or in the installed
  Python's Scripts folders (system and per-user, `deploy/scripts/resolve-compose.ps1`); otherwise set
  `SPACEPULSE_COMPOSE` (PowerShell) / `COMPOSE` (sh) to its full path.
- PowerShell 7 (`pwsh`) for the `.ps1` scripts; any POSIX `sh` for the `.sh` scripts.

## 1. Secrets (once)

```powershell
pwsh deploy/scripts/new-env.ps1          # creates git-ignored .env; -Force regenerates all passwords
```

Required variables (11): `MQTT_BACKEND_PASSWORD`, `MQTT_HEALTH_PASSWORD`, `MQTT_DEVICE_PASSWORD_SIM_{ORION,VEGA,LYRA,NOVA,POLARIS,CYGNUS}_01`,
`SPACEPULSE_DEMO_PASSWORD_{EMMA,BEN,FELIX}` (demo passwords ≥ 12 chars). Optional: `MQTT_HOST_BIND` (default `127.0.0.1`),
`MQTT_HOST_PORT` (1883), `SPACEPULSE_HTTP_PORT` (8080), `SPACEPULSE_ALLOWED_ORIGIN` (`http://localhost:8080`; must equal
the browser origin exactly — change it together with `SPACEPULSE_HTTP_PORT`, otherwise unsafe API calls **and every
`/hubs/` request** are rejected with 403 `request.origin-invalid`).

ITER-02 optional variables (no secrets; the human adds them to `.env.example` — agents do not edit it):

```dotenv
SPACEPULSE_GRACE_PERIOD_SECONDS=60
SIM_SCENARIO=ghost-booking
```

| Variable | Compose default | Maps to | Notes |
|---|---|---|---|
| `SPACEPULSE_GRACE_PERIOD_SECONDS` | `60` | backend `SpacePulse__Timers__GracePeriodSeconds` | Check-in grace after booking start before ghost evaluation. Allowed **30–3600** (backend fails at startup otherwise, SR-REL-07); app default without compose is 600. |
| `SIM_SCENARIO` | `ghost-booking` | simulator `SIM_SCENARIO` | Bundled scenario name (`^[a-z0-9-]{1,40}$`) resolved as `/app/scenarios/<name>.json` (`SIM_SCENARIO_DIR`); wins over `SIM_CONFIG`. `baseline-6-rooms` restores the ITER-01 behaviour. Unknown name ⇒ simulator exits with the list of available scenarios. |

Changing either value needs a container re-create (`start.ps1 -NoBuild` after `stop`), not a rebuild.
Instead of `.env` you may export them in the process environment (CI); **process env values override `.env`**
(podman-compose behaviour). Never paste the values into issues, logs or chat.

## 2. Start / stop

```powershell
pwsh deploy/scripts/start.ps1            # build + start + wait; prints http://localhost:8080
pwsh deploy/scripts/start.ps1 -NoBuild   # images already built (fast path, US-001-AC1 ≤ 90 s)
pwsh deploy/scripts/stop.ps1             # down, volumes kept (-Volumes deletes SQLite + broker data)
```
```sh
sh deploy/scripts/start.sh [--no-build]
sh deploy/scripts/stop.sh [-v]
```

- `start` uses `--env-file .env` if `.env` exists (existence check only), otherwise verifies that every required
  variable is set. It never prints secrets.
- `start.ps1` builds the images with `podman build` and then runs `podman-compose up -d`. Reason: podman-compose 1.6.0
  on **Windows** treats an absolute `C:\…` build context as a git URL and drops `dockerfile:` ("no Containerfile found"),
  so `up --build` fails there. `start.sh` runs `podman-compose build` and then `up -d` (works on Linux/macOS).
- After building, both scripts run `up -d --force-recreate`, so an already-running stack is replaced with containers
  from the new images (DEF-002; volumes are kept). `-NoBuild` / `--no-build` uses plain `up -d` (running containers
  are left as they are).
- Do **not** use `up --wait` (hangs, ADR-0002); `wait-healthy` polls instead. `podman-compose up` itself already waits
  for each `depends_on: service_healthy` in order, so most of the start time is spent in `up`.
- `up -d` is bounded by the same timeout (`-TimeoutSeconds` / `START_TIMEOUT`, default 90 s); image builds run before
  it and are not bounded. If `up` does not finish in time, the script aborts it, prints the current container status
  (via `wait-healthy`) and exits 1; containers may be half-started, so run `stop` before retrying.
- **Existing database from before 2026-11-28:** the Identity migration was regenerated (CR-03). If your
  `spacepulse_backend-data` volume predates that, reset it once (deletes SQLite + broker data):
  `pwsh deploy/scripts/stop.ps1 -Volumes` (sh: `sh deploy/scripts/stop.sh -v`), then `start` again.
- Open <http://localhost:8080>. Only the frontend (nginx) is published (`127.0.0.1:8080`); the backend has no host port.
  The broker is published on `127.0.0.1:1883` for the E84 kit / local tools.

Measured (Podman 5.4.2, WSL, 4 CPU): cold image builds backend ≈ 5 min, frontend ≈ 3 min, simulator ≈ 2 min;
`start.ps1 -NoBuild` from `down` to all-healthy 49–77 s; `start.ps1` with warm layer cache 160–170 s when backend
sources changed (rebuild of the publish layer). 2026-11-28 (ITER-01-T07): `start.ps1` = builds 71.3 s (backend
13.7 s cached, simulator 6.5 s, frontend 51.0 s) + start 49.7 s; `start.ps1 -NoBuild` after `stop` = start 61.9 s.

`start.ps1` and `start.sh` print the two phases separately: `SpacePulse is up (start X s, builds Y s, total Z s)`. The
90 s start budget (US-001-AC1) applies to **start** only (`up` → all healthy); image builds are not bounded. If the start
phase exceeds 90 s, a yellow `WARNING` line is printed (the exit code stays 0 when the stack is healthy).

### Demo path (DEF-001)

A start **with** a rebuild exceeds 90 s whenever sources changed (backend publish layer alone ≈ 2 min, cold builds
several minutes). Never build during the demo slot:

1. **Before the demo** (≥ 15 min ahead, on the demo laptop, network available):
   `pwsh deploy/scripts/start.ps1` — builds all images, starts and checks health. Optionally run the smoke checks
   (section 3, *not* `acl-smoke` if others are using the stack), then `pwsh deploy/scripts/stop.ps1` (volumes kept).
2. **Demo start:** `pwsh deploy/scripts/start.ps1 -NoBuild` (sh: `--no-build`) — uses the pre-built images,
   measured 49–77 s to all-healthy. Base images are digest-pinned and already local, so nothing is pulled.
3. Leaving the stack running from step 1 is equally fine; a running stack needs no start at all.
4. If a code change must go in after step 1, rebuild and verify it *outside* the demo slot (repeat step 1).

### Demo timing: ghost-booking scenario (ITER-02)

The simulator runs `ghost-booking` by default (`src/simulator/scenarios/ghost-booking.json`). Its script starts at
**T0 = the moment all six devices are connected to the broker**, logged once by the simulator as
`scenario script started T0 …` (normally a few seconds after container start, later if the broker was slow; the
container start time is *not* T0). It then loops every **720 s** (12 min) without reconnecting (boot IDs unchanged):

| Room | Behaviour per 720 s cycle | Demo use |
|---|---|---|
| Orion, Vega | Vacant throughout | Ghost booking ⇒ auto-release after grace (60 s) |
| Polaris | **Offline T0+120 s … T0+330 s** (graceful), vacant otherwise | Booking during the outage ⇒ *Unverified* / not released (fail-safe) |
| Lyra | Toggles occupied/vacant every 45 s | Live presence / check-in by presence |
| Nova | Occupied throughout | — |
| Cygnus | Occupied until T0+360 s, then vacant | — |

How to time the demo:

1. Find T0 — the timestamp at the start of the simulator's `scenario script started T0` log line (PowerShell):
   `podman logs spacepulse_simulator_1 2>&1 | Select-String 'started T0'`
   (container name = project `spacepulse` + service `simulator`, as shown by `podman ps`; if your compose provider
   names it `spacepulse-simulator-1`, use that). No match ⇒ not all six devices are connected yet, the script has not
   started. Cycle position = (now − T0) mod 720 s.
2. Ghost release (Orion/Vega): create a booking that starts now (or within the check-in lead), do **not** check in;
   with `SPACEPULSE_GRACE_PERIOD_SECONDS=60` it is released ≈ 5–10 s (settle + sweep) after start + 60 s.
   Any cycle position works, Orion/Vega are always vacant. The evaluated window runs from check-in opening (booking
   creation, or start − 10 min if created earlier) to grace expiry — so book shortly before/at the start.
3. Polaris offline (fail-safe): start the booking so that its grace window lies inside **T0+120…330 s** of a cycle,
   e.g. book (starting now) at cycle position ≈ 130 s ⇒ grace expires at ≈ 190 s with Polaris unknown/offline ⇒
   **Unverified**, booking kept. Outside that window Polaris is vacant and behaves like Orion.
4. **Do not restart the simulator** (or `acl-smoke`, which stops it) during a running booking: a restart creates new
   boot IDs, so the evidence for that booking is broken and it is classified **Unverified** (fail-safe, not released)
   and T0 moves. If you had to restart it, create fresh bookings afterwards.
5. For a deterministic demo: `stop` + `start.ps1 -NoBuild` about 2 minutes before the Polaris part, note T0 (step 1), then
   show Orion first (any time) and Polaris between T0+120 and T0+330 s.

## 3. Smoke checks

> **Warning:** `acl-smoke` **stops `backend` and `simulator` for ~15 s** (see below). Never run it during a live demo
> or while someone is testing the running stack (QA session); `/health/ready` returns 503 and sessions see errors.

```powershell
curl.exe -s -i http://localhost:8080/health/ready     # 200 {"status":"Healthy","checks":{"sqlite":"Healthy","mqtt":"Healthy"}}
pwsh deploy/scripts/acl-smoke.ps1                     # broker ACL (SEC-REQ-13)
```

- `acl-smoke` runs inside the broker container (`podman exec`; credentials stay in the container env) and checks:
  (a) anonymous and wrong-password connects refused, (b) `sim-orion-01` → own `status` delivered to the backend
  subscriber, (c) `sim-orion-01` → `sim-vega-01/telemetry|status` **not** delivered, (d) `sim-orion-01` cannot receive
  `sim-vega-01/cmd` while `sim-vega-01` (control) does, (e) backend reads `+/status`, `+/telemetry`; extra: devices
  cannot read `$SYS`; plus an anonymous connect from a throwaway client container on the compose network.
- Because the broker forces **client id = username** (`use_username_as_clientid`, SEC-03), two live connections with
  the same username kick each other. `acl-smoke` therefore **stops the running `backend` and `simulator` containers**
  for its duration (~15 s, `/health/ready` is 503 meanwhile) and starts them again afterwards; the smoke never uses one
  username for two concurrent clients. `-NoQuiesce` (ps1) / `ACL_SMOKE_NO_QUIESCE=1` (sh) skips this.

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
