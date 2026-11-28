# Integration Report — INT-ITER-00 (T09, Gate F)

| Field | Value |
|---|---|
| Engineer | integration-engineer |
| Commit / branch | `main` @ `3d405d2` + **uncommitted** ITER-00 working tree (nothing committed/pushed) |
| Environment | Local Windows host, PowerShell 7.6.10, Podman + podman-compose, project `spacepulse`, http://localhost:8080 (loopback). Secrets via the session secrets script (never printed); `.env` used by `start.ps1` (existence check only, not opened). |
| Date | 2026-11-28, 01:44–02:12 CET |
| Inputs | QA report `docs/quality/ITER-00-qa-report.md`, contracts `docs/architecture/contracts/*`, `docs/architecture/seed-data.md`, `deploy/**` |
| Verdict | **INTEGRATED** (final, after re-validation on the frozen tree 02:31–02:37 CET, §12). First run (01:44–02:12): NOT_INTEGRATED because of DEF-002 and DEF-003. Both are now fixed and verified. |

## 1. Gate F checklist

| Check | Command / method | Result | Evidence |
|---|---|---|---|
| Clean-state build (all components) | `stop.ps1 -Volumes` then `start.ps1` (builds 3 images with `podman build`) | PASSED | §2 |
| Integrated startup + health checks | `start.ps1`, `start.ps1 -NoBuild`, `/health/ready` | PASSED | §2, §3 step 1 |
| Migrations from empty DB | first start after volume deletion | PASSED (indirect) | backend became healthy (`sqlite` Healthy), 7 rooms + 6 devices + 3 users seeded; next start logs `Rooms seed applied (7 rooms existed before)` |
| Migrations from previous release | — | NOT_APPLICABLE | first release, no prior schema |
| Contract checks (REST/MQTT) | code/config reading + live responses + `validate_mqtt_contracts.py` | PASSED | §5 |
| Real-time path (simulator → broker → backend → UI) | `/devices` polling, lastSeen advancing; Playwright devices test | PASSED | §3 steps 9–10, §6 |
| E2E workflows for this increment | curl demo flow + Playwright 9 tests | curl flow PASSED on both builds; Playwright 9/9 on the 01:46 frontend, **8/9 on the final frontend (FAILED, DEF-003)** | §3, §6, §10 |
| Regression suite | dotnet test, pytest, contract validator, `ng test` | PASSED on the final tree (ng test 75/75). The earlier failure happened on a tree that was being edited at the time | §7, §10 |
| Configuration / env review | compose vs `start.ps1` required vars vs `devices.txt` vs ACL | PASSED | §5; `.env.example` NOT_CHECKED (org content policy forbids opening `.env*`) |
| Resilience (restart simulator / backend) | `podman restart …` | PASSED | §4 |
| Broker ACL smoke | `deploy/scripts/acl-smoke.ps1` (run alone, once) | PASSED 11/11 | §4.3 |

## 2. Startup timings (US-001-AC1 ≤ 90 s with images present)

| Step | Command | Result | Elapsed |
|---|---|---|---|
| Reset | `deploy/scripts/stop.ps1 -Volumes` | rc 0; `spacepulse_broker-data`, `spacepulse_backend-data` removed | 22.2 s |
| Start (default, with build) | `deploy/scripts/start.ps1` | rc 0, all 4 containers healthy. Builds (layer cache warm): backend 14.6 s, simulator 7.7 s, frontend 6.5 s | **78.8 s** (script), 80.8 s wall |
| Stop (keep volumes) | `deploy/scripts/stop.ps1` | rc 0 | 10.9 s |
| Start from existing images | `deploy/scripts/start.ps1 -NoBuild` | rc 0, "All 4 container(s) healthy after 9.3 s" (after `up -d`) | **44.8 s** (script), 45.9 s wall → **≤ 90 s PASS** |

Note: the build timings are warm-cache numbers; a cold build (no layer cache) was not measured (NOT_RUN).

## 3. End-to-end demo flow (curl via nginx, `Origin: http://localhost:8080`)

| # | Step | Expected | Actual |
|---|---|---|---|
| 1 | `GET /health/ready` | 200 | 200 `{"status":"Healthy","checks":{"sqlite":"Healthy","mqtt":"Healthy"}}` |
| 2 | Emma `POST /api/v1/auth/login` | 200 `Me` + cookie | 200 `{"userId":"43f1…","displayName":"Emma","role":"Employee"}`, cookie `__Host-spacepulse` |
| 3 | `GET /api/v1/auth/me` | name + role | 200 Emma / Employee |
| 4 | `GET /api/v1/rooms` | 7 rooms per seed-data | 7: atlas/4/[whiteboard], cygnus/10/[display,video-conference,whiteboard], lyra/12/[display,video-conference], nova/2/[], orion/6/[display], polaris/8/[display,whiteboard], vega/4/[] — exact match with seed-data §2 |
| 5 | Emma `GET /api/v1/devices` | 403 `auth.forbidden` | 403 ProblemDetails `code: auth.forbidden` |
| 6 | `POST /api/v1/auth/logout` | 204 | 204 |
| 7 | Replay old cookie on `/auth/me` and `/rooms` | 401 | 401 `auth.required` (both) |
| 8 | Felix login | 200 FacilityManager | 200 `displayName: Felix, role: FacilityManager` |
| 9 | Felix `GET /api/v1/devices` | 6 SIMULATED Online | 6 devices (cygnus, lyra, nova, orion, polaris, vega — sorted by roomId), all `SIMULATED`, `Online`, `softwareVersion: sim-0.1.0+presence@sim`, `lastSeenUtc` ISO-8601 UTC (`2026-11-28T00:49:00.665Z`) |
| 10 | Second `/devices` 16 s later | lastSeen advances | all 6 still Online, `lastSeenUtc` advanced by 15 s each (00:48:20 → 00:48:35) |

## 4. Resilience

### 4.1 Simulator restart (`podman restart spacepulse_simulator_1`)
- t+2.4 s: all 6 `Offline` (LWT/shutdown status ingested), t+**3.5 s**: all 6 `Online` with `lastSeenUtc` later than the restart → **PASS** (≤ 15 s).
- Backend log shows retained status from the previous simulator run rejected with `reason=stale_boot` at backend start — designed behaviour; fresh messages accepted immediately.

### 4.2 Backend restart (`podman restart spacepulse_backend_1`)
- Backend gets a **new IP** (10.89.10.7 → 10.89.10.8); nginx re-resolves (`resolver … valid=10s`). Measured with `curl -m 2`: 502 at t+9 s, **200 at t+16.2 s**. All 6 devices `Online` again right after re-login (≈ 5 s after ready).
- First run without a curl timeout measured 42 s because individual probes hung on the stale upstream; with `-m 2` probes the recovery is 16 s. Informational (OBS-INT-02).
- Sessions: after `podman restart` (same container) the **old cookie remained valid** (200). DataProtection keys are in the container filesystem, which survives a restart; QA OBS-05 (re-login required) applies to container *recreation* (`stop.ps1`/`start.ps1`), not to `restart`. Consistent with OBS-05, no defect.

### 4.3 ACL smoke (run alone, once)
`pwsh deploy/scripts/acl-smoke.ps1` → **ACL SMOKE: ALL PASS** (10 in-broker checks + 1 network-client check: anonymous refused, wrong password refused, own status/telemetry delivered to backend, cross-device telemetry/status/cmd blocked, `$SYS` blocked for devices), rc 0, 26.5 s. Backend + simulator stopped and restarted by the script; 15 s later all 4 containers `healthy`, `/health/ready` 200.

## 5. Contract consistency matrix

| Item | Source of truth | Consumer(s) checked | Result |
|---|---|---|---|
| Rooms (7, ids/names/capacity/equipment) | seed-data §2 | backend `Rooms/Domain/Room.cs` `RoomSeed`; live `/rooms` | ✅ identical |
| Device registry (6, `sim-<room>-01`, SIMULATED, active) | seed-data §3 | backend `DeviceSeed` (generated from 6 room ids); simulator `scenarios/baseline-6-rooms.json`; `deploy/mosquitto/devices.txt`; live `/devices` | ✅ identical; Atlas has no device everywhere |
| MQTT orgId `aau` | seed-data §1/§4 | simulator scenario `orgId: aau`; backend `Organization.MqttOrgId`; ACL template literal `aau` | ✅ |
| Topic layout `spacepulse/v1/{org}/devices/{id}/{kind}` | contracts mqtt-*-v1 | simulator `payloads.topic`; backend subscribes `+/status`, `+/telemetry` (QoS 1, no `#`) and validates 6 segments; ACL: devices write own telemetry/status/ack, read own cmd; backend read +/telemetry,+/status,+/ack, write +/cmd | ✅ (backend read of `+/ack` is granted but not yet subscribed — ITER-01 scope) |
| Device MQTT identity | seed-data §4 (username = deviceId, one connection per device, own LWT) | simulator `device.py`: `client_id=device_id`, `username_pw_set(device_id, …)`, retained LWT on own status topic | ✅ |
| Secret variables | compose | `start.ps1` required list (11 vars) = compose broker/backend/simulator env; `devices.txt` 6 ids ↔ `MQTT_DEVICE_PASSWORD_SIM_*_01` | ✅; `.env.example` NOT_CHECKED (policy) |
| Demo users | ADR-0007 / seed-data §5 | compose `SpacePulse__DemoUsers__0..2` Emma/Employee, Ben/Employee, Felix/FacilityManager; backend log "3 demo users configured" | ✅ |
| REST `Me` | rest-api-v1 §2 | backend `MeResponse(UserId, DisplayName, Role)`; frontend `Me {userId, displayName, role}` | ✅ |
| REST `Room` | rest-api-v1 §2 | backend `RoomDto(RoomId, Name, Capacity, Equipment)`; frontend `Room` | ✅ |
| REST `Device` | rest-api-v1 §2 | backend `DeviceDto` (lastSeenUtc/softwareVersion omitted when null); frontend `Device` (both optional); enum values `SIMULATED/HW-PHYSICAL/HW-REMOTE`, `Online/Offline/Unknown` | ✅ |
| Endpoints A1–A3, R1, D1, health | rest-api-v1 §1/§4 | frontend `ApiPaths`/`HealthPaths`; nginx proxies `/api/`, `/hubs/`, exactly `/health/live` + `/health/ready` | ✅ |
| ProblemDetails + codes | rest-api-v1 §3 | live 403 `auth.forbidden`, 401 `auth.required`; frontend `ProblemCode` union | ✅ |
| JSON schemas single source | `docs/architecture/contracts/schemas` | simulator Containerfile `COPY docs/architecture/contracts/schemas ./schemas` + `SIM_SCHEMA_DIR=/app/schemas` (local default resolves to the same repo path); backend csproj `<None Include="$(SpacePulseContractsDir)schemas\mqtt-{status,telemetry}-v1.schema.json" Link=…>`, backend Containerfile copies the same dir | ✅ no hand copies |
| Contract fixtures | `docs/architecture/contracts/fixtures` | `py scripts/validate_mqtt_contracts.py`: 13 valid passed, 18 invalid rejected, 6 semantic skipped (owned by consumer tests), 0 failures | ✅ |

## 6. Browser E2E (QA Playwright suite)

`npx playwright test` (Chromium, 1 worker) against the running stack: **9/9 passed** in 1.0 min (sign-in AC1/AC2/AC3/AC5, roles AC4 UI, Felix devices 6 SIMULATED Online with last-seen advancing, 3 axe report-only scans).
Run from a copy of `tests/e2e` in `%TEMP%` (node_modules via junction) because the suite writes evidence to a hard-coded `docs/quality/evidence/ITER-00/` path that this role may not modify; QA evidence was **not** overwritten. TEMP copy removed afterwards; global teardown removed `.auth/`.
Covers the frontend image built at 01:46 (before the concurrent edits in DEF-001).

## 7. Regression

| Suite | Command | Result |
|---|---|---|
| Backend | `dotnet test src/backend` | **113 passed, 0 failed** (DeviceIntegration 51, Architecture 13, Api 49) |
| Simulator | `src/simulator/.venv/Scripts/python -m pytest -q src/simulator` | **67 passed** |
| MQTT contracts | `py scripts/validate_mqtt_contracts.py` | rc 0, 0 failures |
| Frontend unit | `npx ng test --watch=false` (src/frontend) | Run 1 (01:53, during concurrent edits): 65 passed / **1 failed** (`rooms-page.spec.ts:74` expected "Rooms couldn't be loaded.") — `rooms-page.spec.ts` was rewritten at 01:53:12, i.e. mid-run. Run 2 (alone): **67/67 passed**. See DEF-001. |
| Frontend unit (final) | rerun after edits settled (no change for 3 min, last 01:58:19) | **75/75 passed**, 12 files (§10) |

## 8. Failures and routing

| ID | Severity | Issue | Owner agent | Reproduction |
|---|---|---|---|---|
| DEF-001 | Minor (process) | Another agent edited frontend sources and specs **during** Gate F, between 01:50 and 01:58: `sign-in-page.ts`, `page-alert.ts`, `devices-page.ts`, `rooms-page.ts`, `connection-banner.ts`, `page-heading.ts`, `app-shell.ts`, `styles.css` and 5 specs (UX review fixes). One `ng test` run failed because it ran while files were being changed. Handled by re-validating after the edits stopped (§10). Freeze the tree during Gate F. | orchestrator | `Get-ChildItem src/frontend/src -Recurse -File \| ? LastWriteTime -gt '2026-11-28T01:45'` |
| DEF-002 | Major | When the stack is already running, `deploy/scripts/start.ps1` (default, with build) rebuilds the images, but `podman-compose up -d` does **not** recreate the containers. The old image keeps running and the script still reports success. Observed: frontend image `cbad3e04a249` built, container still on `3d7be14c9796`, "Up 15 minutes". A developer or demo operator who runs `start.ps1` after changing code silently gets the stale build. | devops-engineer | Stack running → edit frontend → `pwsh deploy/scripts/start.ps1` → compare `podman inspect spacepulse_frontend_1 --format '{{.Image}}'` with `podman image inspect localhost/spacepulse-frontend:dev --format '{{.Id}}'` (differ). Workaround: `stop.ps1` then `start.ps1 -NoBuild`. Fix options: `up -d --force-recreate` after a build, or compare image IDs. |
| DEF-003 | Major (regression suite) | QA Playwright `specs/roles.spec.ts:63` (`US-001-AC3 UI`) fails on the final frontend with a strict-mode violation: `getByText('Simulation active')` matches 2 elements. The UX-02 header change renders the pill twice, as `simulation-pill-narrow` (`sm:hidden`) and `simulation-pill-wide` (`hidden sm:inline-flex`), and only one is visible at a time. The product behaviour matches UX spec v1.1. The test locator is outdated. | qa-engineer (update locator, e.g. `getByTestId('simulation-pill').filter({ visible: true })` or `:visible`); frontend-developer FYI | Final stack → `cd tests/e2e; npx playwright test specs/roles.spec.ts -g "US-001-AC3"` → 1 failed, "strict mode violation … resolved to 2 elements" |

Observations (no defect):
- OBS-INT-01: `.env.example` could not be cross-checked against compose (org content policy blocks `.env*`). Owner of a check: devops-engineer / CI.
- OBS-INT-02: after a backend container restart the backend IP changes; nginx recovers via `resolver valid=10s` (16 s to ready). Clients without a timeout may hang during that window (default nginx `proxy_connect_timeout` 60 s). Consider a short `proxy_connect_timeout` (devops-engineer, low).
- OBS-INT-03: ACL template grants backend `read +/ack` while the backend subscribes only status/telemetry in ITER-00 — intentional for ITER-01 commands.

## 10. Re-validation on the settled tree (02:01–02:12)

| Step | Command | Result |
|---|---|---|
| Wait until the tree was quiet | polled mtimes of `src/`, `deploy/`, `tests/` | last change 01:58:19, then no changes for ≥ 180 s |
| Rebuild | `start.ps1` (stack running) | rc 0, "up after 63.9 s"; builds: backend 17.0 s, simulator 8.3 s, frontend 26.4 s. **Frontend container not recreated** → DEF-002 |
| Recreate | `stop.ps1`, then `start.ps1 -NoBuild` | rc 0, **46.0 s** (≤ 90 s PASS); all 3 app containers now run their tagged image IDs |
| Frontend unit | `npx ng test --watch=false` | **75/75 passed** |
| Playwright | `npx playwright test` (TEMP copy, see §6) | **8 passed, 1 failed** (DEF-003). The rerun of that single test confirmed the strict-mode cause. One rerun attempt got 429 from global setup because the login rate limit (5/min) had been used up; the retry after 70 s ran normally. |
| Live API | `/health/ready` 200; Felix login 200; `/devices` twice 16 s apart | 6 SIMULATED Online, `lastSeenUtc` advanced ~16 s for every device |
| Final state | `podman ps` | broker, backend, simulator, frontend all `healthy`. The stack is left running |

Note: the logout `curl` in the final live check returned `000` (no HTTP response captured by the harness). A separate logout probe returned 401 as expected, so the endpoint works. That Felix session may stay valid until it expires; it is demo data only.

## 11. Verdict (first run — superseded by §12)

**NOT_INTEGRATED.** The integration path is functionally sound:
- startup ≤ 90 s from images
- empty-DB start and seeding
- demo flow
- REST, MQTT, seed and schema contracts consistent across all components
- simulator/backend restart recovery
- ACL isolation
- backend, simulator, contract and frontend unit suites green

Gate F still requires the accepted regression suite to pass on the deliverable tree. That needs DEF-003, which is a test-only fix. It also needs DEF-002 fixed, or explicitly accepted with the documented `stop` → `start` workaround, because the one-command start must deploy what it builds. Re-run after the fixes: `stop.ps1`, `start.ps1`, `npx playwright test` (expect 9/9). That should take ~5 min.

## 12. Re-validation on the frozen tree (02:31–02:37 CET)

Context: the orchestrator froze the tree. Fixed since §10:
- DEF-002: `start.ps1`/`start.sh` now run `up -d --force-recreate` after a build. The orchestrator verified the live container swap at 02:2x.
- DEF-003: the QA locator is updated.
- Frontend UX fixes and DEF-004 (320 px) are included.

Freeze check: no file under `src/`, `deploy/` or `tests/` changed after 02:31 (checked at 02:36:40). Image freshness:
- frontend image `f549e99773b5`, built 02:26:28, is newer than the last frontend source edit (02:24:07)
- backend image `ed990b5d71e9`, built 01:29:56, is newer than the last `src/backend` edit (01:18:18)
- simulator image `2c2c6656d366`, built 00:38:02, is newer than the last `src/simulator` edit (00:29:58)

All three running containers use their tagged image IDs.

| # | Check | Command | Result |
|---|---|---|---|
| R1 | Startup from images (US-001-AC1) | `stop.ps1` → `start.ps1 -NoBuild` | rc 0, "SpacePulse is up after **58.2 s**" (61.7 s wall; `dotnet test` was compiling in parallel). All 4 healthy → **≤ 90 s PASS** |
| R2 | Demo flow (curl via nginx, Origin header) | as §3 | `/health/ready` 200 (sqlite + mqtt Healthy); Emma login 200 → `/auth/me` Emma/Employee → `/rooms` 7 (atlas 4, cygnus 10, lyra 12, nova 2, orion 6, polaris 8, vega 4) → `/devices` 403 `auth.forbidden` → logout 204 → old-cookie replay 401 `auth.required`; Felix login 200 FacilityManager → `/devices` 6 SIMULATED **Online**, `lastSeenUtc` advanced 15 s (01:34:28.7Z → 01:34:43.7Z) for all 6; Felix logout 204 → **PASS** |
| R3 | QA Playwright suite | `cd tests/e2e; npx playwright test` (from the repo; evidence written to `docs/quality/evidence/ITER-00/`, as agreed) started ≥ 60 s after R2 logins | **13/13 passed** (36.8 s). Covers US-002-AC1–AC5, US-001-AC3 UI, UX-02 / UX-SH-12/13/16/17, DEF-004 at 320 px, plus axe scans. `.auth/` was removed by teardown |
| R4 | Frontend unit | `npx ng test --watch=false` | **76/76 passed** (12 files) |
| R5 | Backend | `dotnet test src/backend` | **113/113 passed** (DeviceIntegration 51, Architecture 13, Api 49) |
| R6 | Final state | `podman ps`, `/health/ready` | broker, backend, simulator, frontend `healthy`; ready 200. The stack is left running |

Not re-run in §12 (no change to the relevant sources since the first run):
- simulator pytest (67 passed)
- contract validator (0 failures)
- ACL smoke (11/11 passed; run only once, as instructed)
- resilience restarts
- contract consistency matrix (§5)

Defect status: DEF-001 acknowledged by the orchestrator (tree frozen for this run) → closed. DEF-002 fixed (orchestrator-verified; `-NoBuild` path re-verified here). DEF-003 fixed (R3 13/13). OBS-INT-01..03 remain informational.

### Final verdict: **INTEGRATED**

ITER-00 meets every Gate F check on the frozen tree:
- startup within 90 s from existing images
- empty-DB start (first run)
- contracts consistent across all components
- real-time simulator → backend → UI path
- E2E 13/13
- all regression suites green

The only N/A item is the upgrade-path migration, because this is the first release. Cold-build timing remains NOT_RUN.

## 9. Known limitations
- Cold (no-cache) image build time not measured.
- Upgrade-path migration not applicable (first release).
- Hardware: none in ITER-00; all device evidence is `SIMULATED`.

## Hardware / simulation evidence
| Scenario | Evidence class | Result |
|---|---|---|
| 6 devices Online, lastSeen advancing | SIMULATED | PASS |
| Simulator restart → Online ≤ 15 s | SIMULATED | PASS (3.5 s) |
| Broker ACL isolation | SIMULATED (mosquitto_pub/sub clients) | PASS |
