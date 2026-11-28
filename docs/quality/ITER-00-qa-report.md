# QA Report — ITER-00 (ITER-00-T08) — US-001, US-002, US-007 AC1–AC2

| Field | Value |
|---|---|
| Report ID | `QA-ITER-00` (covers `QA-FEAT-001` + US-007 AC1–AC2 of FEAT-003) |
| Author | qa-engineer |
| Date | 2026-11-28 (01:08–01:45 CET) |
| Build under test | Working tree on `3d405d2` + uncommitted ITER-00 changes; stack rebuilt by `deploy/scripts/start.ps1` at 01:31 CET (Podman, project `spacepulse`) |
| AC sources | FEAT-001 v2.1 (US-001 AC1–AC6, US-002 AC1–AC5); FEAT-003 US-007-AC1/AC2 (backlog: ITER-00 scope AC1–AC2); UX: `docs/ux/specs/sign-in-and-app-shell.md`; REST: `rest-api-v1.md` |
| Evidence class | All device evidence is **SIMULATED** (simulator scenario `baseline-6-rooms`). No HW-REMOTE / HW-PHYSICAL claims. |
| **Verdict** | **US-001: VERIFIED** (AC4 static only, see table) · **US-002: VERIFIED** · **US-007 AC1–AC2: VERIFIED** · Overall **PASS** with 1 low-severity defect and observations |
| **Re-verification c3 (02:11–02:25)** | Stories unchanged **VERIFIED**; DEF-003 **CLOSED**; axe 0 violations (incl. sign-in error + empty-submit states). UX-02 at 320 px **FAIL** → **DEF-004** (Medium). c3 verdict **FAIL** — see §11 |
| **Re-verification c4 (02:27–02:35)** | DEF-004 **CLOSED**; Playwright **13/13**; frontend unit 76/76; axe 0 violations on 6 scans. Stories **VERIFIED**. c4 verdict **PASS** — see §12 |

## 1. Scope
In scope: every committed ITER-00 AC listed above, verified against the running stack (browser E2E, curl, container operations) and the automated suites. Out of scope: booking-based 403 (US-002-AC4 booking variant, moves to ITER-01), US-007 AC3–AC4 (ITER-02), CI run on a real push (US-001-AC4, see §4).

## 2. Risk analysis (what was emphasised)
| Risk | Mitigation in this run |
|---|---|
| Auth bypass / stale session after logout (security) | API + browser replay of the **old cookie** after logout; 401 for every guarded API without session; role check both UI and API |
| Credential/PII leakage in logs (BR-032) | Live container log scan with in-memory comparison against all 11 secret values, e-mails, names, cookie names |
| Health endpoint lies during broker outage | Two real broker stop/start cycles with sub-second polling |
| Start-up time near the 90 s limit (D-03) | Two full stop/start measurements with the documented command |
| CSRF / brute force | 415, foreign/missing Origin 403, rate limit 429 + Retry-After |
| Flaky UI timing | Deterministic waits on state, not sleeps; last-seen asserted via `datetime` attribute advance |

## 3. Test data and environment
- Windows 11, PowerShell 7.6.10, Podman + podman-compose, Node 24.22.3, Playwright 1.65.1 (Chromium headless shell 159), @axe-core/playwright 4.14.1, .NET 10 SDK, Python venv of the simulator.
- Seeded users Emma (Employee), Ben (Employee), Felix (FacilityManager); passwords supplied **only** via env vars from the operator's local secrets script (never printed, stored, or written to tests/reports; screenshots mask password fields; Playwright trace/video off).
- Cookie jars: `$env:TEMP\sp-qa-<guid>` (deleted by `api-checks.ps1`); Playwright session files `tests/e2e/.auth/` (git-ignored, sessions logged out + folder deleted in global teardown).
- Login rate limit 5/min per client IP (nginx X-Forwarded-For trusted from compose subnet only) → runs spaced ≥ 60 s.

## 4. Traceability — AC → test/evidence → result

| AC | Verification | Evidence | Result |
|---|---|---|---|
| **US-001-AC1** start ≤ 90 s, all healthy | `deploy/scripts/stop.ps1` → `deploy/scripts/start.ps1` (secrets in process env, compose on PATH), 2 runs | Run 1: "SpacePulse is up after **95.9 s**" (backend image layer cache miss, `Built … backend in 38,3 s`); Run 2: "SpacePulse is up after **58.8 s**" (warm cache, backend 8,5 s). Both: "All 4 container(s) healthy" (4.3 s / 8.2 s after `up -d`). | **PASS** (with images + layer cache present). See **DEF-001** (Low) for the cold-layer case |
| **US-001-AC2** `/health/ready` semantics | Polling every 250 ms around `podman stop/start spacepulse_broker_1` (2 cycles) | Before: `200 {"status":"Healthy","checks":{"sqlite":"Healthy","mqtt":"Healthy"}}`. After stop: first `503 {"status":"Unhealthy","checks":{"sqlite":"Healthy","mqtt":"Unhealthy"}}` at **1.3 s** / **1.2 s** after `podman stop` was issued (limit 30 s). `/health/live` = 200 during outage. After start: 200 Healthy again **2.9 s** after `podman start`. `wait-healthy.ps1`: "All 4 container(s) healthy after 9.4 s". Backend + all 6 simulated devices reconnected automatically (logs). | **PASS** |
| **US-001-AC3** 6 SIMULATED devices, lastSeen ≤ 15 s, advancing | API: `tests/e2e/api-checks.ps1` (Felix GET /devices twice, 16 s apart), 2 runs. UI: `roles.spec.ts` "US-001-AC3 UI" | Run 01:24: #1 200, 6 devices `sim-*-01`, all `SIMULATED`, max age 0.2 s; #2 max age 0.7 s; lastSeen advanced **6/6**. Run 01:36 (after restart): max age 2.9 s / 0.2 s, advanced **6/6**, connection `Online`. UI: 6 rows, each "SIMULATED" + "Online", caption "Devices (6)", legend, "Simulation active" pill, every `<time datetime>` advanced within 25 s. Screenshots `devices-felix-1280.png`, `devices-felix-360.png` | **PASS** |
| **US-001-AC4** CI build + smoke, fails on failure | Static only: `.github/workflows/ci.yml` present | No push performed (task forbids commit/push) | **NOT_RUN** (needs a CI run on push; owner devops/orchestrator) |
| **US-001-AC5** no credentials committed; env-only secrets | Scan of 195 files (`git ls-files` + `git ls-files -o --exclude-standard` in src/, deploy/, tests/, scripts/; `.env*` excluded, not opened) for (a) the 11 real secret values (in-memory compare) and (b) password-like literals | (a) **0** hits. (b) Only test-only/placeholder literals: `SpacePulseApiFactory.cs` test users `*-Test-Pass-n!` (WebApplicationFactory host, never the stack); `auth.service.spec.ts` `'secret'`/`'wrong'` (HTTP mock); `src/backend/README.md` `<emma-password>` placeholder; UI copy "Enter your password"; backend tests `wrong-password`. Compose has no `${…PASSWORD:-default}` fallbacks; `start.ps1` fails fast if a secret var is missing. `.containerignore` excludes `**/.env*`. | **PASS** — caveat OBS-02 (`.env.example` placeholder content not verifiable by QA under content policy; not tracked in git yet) |
| **US-001-AC6 (a)** stdout/stderr only | Code + container inspection | `Program.cs`: `Logging.ClearProviders()` + `AddSimpleConsole` only; simulator `logging.basicConfig` (stderr); mosquitto `log_dest stdout`; nginx `access.log → /dev/stdout`, `error.log → /dev/stderr`. Backend container: no `*.log` files; `/data` holds only `spacepulse.db*`; EF migrations create only `device_devices`, `identity_users`, `identity_sessions`, `room_rooms` (no log tables). | **PASS** |
| **US-001-AC6 (b)** bounded logs + README statement | `deploy/compose.yaml` + `podman inspect` | `x-logging` anchor (`json-file`, `max-size 10m`, `max-file 3`) referenced by all 4 services; `podman inspect` → `LogConfig.Type=json-file, Size=10MB` for broker, backend, simulator, frontend. Statement "Logs are removed with the containers (`stop`). Recreate the demo stack at least every 7 days." in `deploy/README.md` §"Logs and retention (US-001-AC6)" (root README has none — OBS-01). | **PASS** |
| **US-001-AC6 (c)** no PII/secrets in logs | `podman logs --tail 500` per container after the full E2E + API flows (in-memory counts) | Per container (broker 130 lines, backend 28, simulator 14, frontend 179): e-mails **0**, `@spacepulse.local` **0**, `Emma`/`Ben`/`Felix` **0**, secret values **0/11**, cookie name/`Set-Cookie` **0**, word "password" **0**. Backend logs only GUIDs: "User 9b7d05a5-… signed in/out", "Sign-in failed (invalid credentials)". | **PASS** |
| **US-002-AC1** sign-in ≤ 2 s → rooms, name + role, 7 rooms | `sign-in.spec.ts` "US-002-AC1 + AC5" | Click → `/rooms` with "Emma · Employee" and 7 room `h2`s: **862 ms** (run 1), **334 ms** (final run); title "Rooms — SpacePulse"; 7× "Capacity n"; no "Free". API: Emma GET /rooms 200, 7 rooms. Screenshots `rooms-emma-1280/360.png` | **PASS** |
| **US-002-AC2** "Invalid sign-in", no session | `sign-in.spec.ts` "US-002-AC2" | Summary text exactly `Invalid sign-in`; 0 elements with `aria-invalid="true"`; summary focused; no `spacepulse` cookie; `/api/v1/auth/me` 401. Backend log "Sign-in failed (invalid credentials)" (no e-mail). Screenshots `sign-in-empty-*`, `sign-in-error-*` (password field emptied + masked) | **PASS** |
| **US-002-AC3** no session → 401 + sign-in page | `sign-in.spec.ts` "US-002-AC3" + `api-checks.ps1` | `/admin/devices` deep link → `/sign-in` ("Sign in to SpacePulse"); curl without cookie: `/auth/me` 401, `/rooms` 401, `/devices` 401 (2 runs) | **PASS** |
| **US-002-AC4** Emma 403 no data; Felix 200 | `roles.spec.ts` "US-002-AC4 UI" + `api-checks.ps1` | API: Emma GET /devices **403**, body without `sim-`/`lastSeenUtc`; Felix **200** (6 devices). UI: same URL `/admin/devices`, h1 "Not permitted", body "Facility manager access needed. You're signed in as Emma (Employee).", "Go to rooms", **no Devices nav** link, 0 device rows. Screenshots `not-permitted-emma-*`. Felix: Devices nav `aria-current="page"` | **PASS** |
| **US-002-AC5** sign-out → old session 401 | `sign-in.spec.ts` (UI) + `api-checks.ps1` | UI: "Sign out" → `/sign-in` + "You have signed out."; old cookie replayed from an independent client: `/auth/me` **401**, `/rooms` **401**; Back → stays on `/sign-in`. API: logout **204**, replay `/auth/me` 401, `/rooms` 401 (2 runs) | **PASS** |
| **US-007-AC1** heartbeat ≤ 10 s, state ≤ 10 s, ≥ 6 rooms | Simulator log + live API + pytest | Simulator start line: `scenario=baseline-6-rooms seed=42 devices=6 heartbeat=5s telemetry=5s`; live lastSeen age ≤ 2.9 s at every call and advancing 6/6 in 16 s; simulator pytest 67 passed | **PASS** (SIMULATED) |
| **US-007-AC2** every message contract-valid, derived fields only, `SIMULATED` | Contract validation + simulator pytest + live ingress | `py scripts/validate_mqtt_contracts.py`: "valid: 13 passed, invalid: 18 rejected, 6 semantic-skipped, failures: 0"; simulator pytest 67 passed; live: backend ingress warning "MQTT message rejected" occurred **0** times in the backend log over the whole run while all 6 devices were ingested; API `evidenceClass` = `SIMULATED` for 6/6 | **PASS** (SIMULATED) |

Additional security checks (ADR-0007, F-03) — all PASS (2 runs):

| Check | Expected | Actual |
|---|---|---|
| Login `Set-Cookie` | HttpOnly, SameSite=Strict | `__Host-spacepulse=<redacted>; path=/; secure; samesite=strict; httponly` |
| POST /auth/logout `Content-Type: text/plain` | 415 `request.json-required` | 415 `request.json-required` |
| POST /auth/logout `Origin: http://evil.example` | 403 `request.origin-invalid` | 403 `request.origin-invalid` |
| POST /auth/logout without Origin | 403 | 403 |
| Felix session after rejected POSTs | still valid (200) | 200 |
| 6 wrong logins within 1 min (after 2 valid) | 429 + Retry-After | `401,401,401,429,429,429`; `Retry-After: 60`; code `auth.rate-limited` (5 permits/min/IP incl. the 2 valid logins) |

Accessibility (axe-core, WCAG 2.0/2.1 A+AA + 2.2 AA tags, report-only): sign-in **0**, rooms (Emma) **0**, not-permitted (Emma) **0**, devices (Felix) **0** violations (`docs/quality/evidence/ITER-00/axe-*.json`, 3 consecutive runs after the fix below). Note: one earlier run reported `color-contrast` (2 nodes) on Not-permitted; root cause was the scan running during the route fade-in animation (reduced opacity). The scan now waits for running animations to finish; not a product defect.

## 5. Failure and edge scenarios executed
Wrong password; no session deep link; Employee on FM route (UI + API); replay of logged-out cookie; Back after sign-out; broker outage + recovery (2×); full stack restart (2×); CSRF content type / foreign Origin / missing Origin; login brute force → 429; 360 px responsive layout (cards instead of table on devices).

## 6. Defects

| ID | Severity | Title | Repro | Expected / actual | Owner |
|---|---|---|---|---|---|
| **DEF-001** | Low | Start command can exceed 90 s when the backend image layer cache is invalidated | With images present, change any backend input (here: first start after the T07 source changes) → `deploy/scripts/stop.ps1; deploy/scripts/start.ps1` | Expected ≤ 90 s; actual **95.9 s** ("Built localhost/spacepulse-backend:dev in 38,3 s"). Immediately repeated with warm cache: 58.8 s. AC1's precondition ("images already present") is met by the warm case; the cold-layer case leaves no margin (~17 s build + ~30 s `podman-compose up -d` + health). Suggest: exclude/report build time separately or document `-NoBuild` for demos; consider parallel `up`. | devops |

No Critical/High/Medium defects found. No regression found.

### Observations (no AC failure)
- **OBS-01** (info) — The AC6(b) retention statement lives in `deploy/README.md`, not the root `README.md`; consider a one-line pointer from the root README. Owner: devops.
- **OBS-02** (info) — `git ls-files` lists no tracked `.env.example`; QA cannot open `.env*` files (org content policy) and so could not verify placeholder content. Ensure `.env.example` is committed with placeholders before the iteration closes. Owner: devops.
- **OBS-03** (info) — `cj.txt` exists in the repo root (git-ignored, looks like a developer cookie jar). Not opened. Recommend deleting it locally. Owner: whoever created it.
- **OBS-04** (info) — `Retry-After` is always the 60 s fallback (fixed-window limiter exposes no RetryAfter metadata), so the UI copy "Try again after hh:mm" may overstate the wait by up to 60 s. Contract-compliant. Owner: backend-developer (optional).
- **OBS-05** (info) — Backend warns that DataProtection keys are stored in a non-persisted container directory; all session cookies become invalid when the backend container is recreated. Acceptable for the demo (users sign in again); note for ops. Owner: backend-developer/devops.

## 7. Regression suites

| Suite | Command | Result |
|---|---|---|
| Backend | `dotnet test src/backend` | **113 passed, 0 failed** (DeviceIntegration.Tests 51, Architecture.Tests 13, Api.Tests 49) |
| Frontend | `cd src/frontend; npx ng test --watch=false` | **66 passed** (10 files), 0 failed |
| Simulator | `src/simulator/.venv/Scripts/python -m pytest src/simulator -q` | **67 passed** in 1.82 s |
| MQTT contracts | `py scripts/validate_mqtt_contracts.py` | valid 13 passed, invalid 18 rejected, 6 semantic-skipped, **failures 0** |
| E2E (new) | `cd tests/e2e; npx playwright test` | **9 passed** (final run 33 s); earlier runs: run 1 7/9 (2 test-code selector bugs, fixed), run 2 9/9 |
| API acceptance (new) | `pwsh tests/e2e/api-checks.ps1` | **20/20 PASS** (01:24 and 01:36 runs) |

Regression suite of accepted critical workflows (to be re-run each iteration): `tests/e2e` (sign-in, wrong password, deep link, role guard, devices, sign-out) + `tests/e2e/api-checks.ps1`.

## 8. Commands executed (actual results)
```text
npm install --save-exact -D @playwright/test@1.65.1 @axe-core/playwright@4.14.1 @types/node@22  → added 7 packages, 0 vulnerabilities
npx playwright install chromium                                                                    → chromium-headless-shell v1255
npx playwright test (01:10)  → 7 passed, 2 failed (test selectors: capacity regex; hidden table at 360 px) → fixed
npx playwright test (01:20)  → 9 passed
tests/e2e/api-checks.ps1 (01:22) → aborted by script bug (ConvertFrom-Json date parsing) → fixed (-DateKind String)
tests/e2e/api-checks.ps1 (01:24) → 20/20 PASS
podman stop/start spacepulse_broker_1 (cycle 1 01:27, cycle 2 01:28) → 503 after 1.3 s / 1.2 s; 200 after 2.9 s
  (an earlier cycle at 01:25 produced no data: measuring helper `H` was shadowed by the PowerShell alias `h`; broker was down ~60 s and recovered)
deploy/scripts/wait-healthy.ps1 → All 4 container(s) healthy after 9.4 s
deploy/scripts/stop.ps1 (13.6 s) ; deploy/scripts/start.ps1 → "SpacePulse is up after 95.9 s"
deploy/scripts/stop.ps1 ; deploy/scripts/start.ps1           → "SpacePulse is up after 58.8 s"
dotnet test src/backend → 113 passed ; npx ng test --watch=false → 66 passed ; pytest → 67 passed ; validate_mqtt_contracts → failures 0
npx playwright test (01:34, after restart) → 9 passed (US-002-AC1 334 ms)
tests/e2e/api-checks.ps1 (01:36, after restart) → 20/20 PASS
podman logs --tail 500 <each container> → 0 PII / secret / cookie occurrences
npx playwright test specs/a11y.spec.ts ×3 (01:38–01:41) → 3 passed each, 0 axe violations on all 4 pages
tests/e2e/api-checks.ps1 -SkipRateLimit (01:42, redaction fix) → 19/19 PASS; Set-Cookie flags "path=/; secure; samesite=strict; httponly"
Final state: 4/4 containers Up (healthy); tests/e2e/.auth removed; no sp-qa-* temp dirs left
```

## 9. Evidence files (`docs/quality/evidence/ITER-00/`)
`sign-in-empty-{1280,360}.png`, `sign-in-error-{1280,360}.png`, `rooms-emma-{1280,360}.png`, `devices-felix-{1280,360}.png`, `not-permitted-emma-{1280,360}.png`, `axe-{sign-in,rooms-emma,not-permitted-emma,devices-felix}.json`. No password is visible in any screenshot (password inputs masked/emptied).

## 10. Known limitations
- US-001-AC4 needs a real CI run on push (not permitted in this task).
- US-007 live evidence is indirect (backend ingress acceptance + lastSeen); QA did not subscribe to the broker directly (would require a device/backend MQTT credential in the QA client).
- E2E suite relies on the login budget (5/min/IP); see `tests/e2e/README.md`.

## 11. Re-verification (c3) — 2026-11-28 02:11–02:25, after UX c3 frontend fixes (UX spec v1.1)

**Build under test:** stack recreated by the orchestrator with the current frontend (http://localhost:8080, 4/4 containers healthy, not restarted by QA). Source tree frozen; QA changed only `tests/e2e/**` and this report.

### 11.1 Verdict (c3)

| Item | Result |
|---|---|
| **US-001** | **VERIFIED** (unchanged; AC3 UI re-run PASS with DEF-003 locator fix, API AC3 PASS) — AC4 still static only (§10) |
| **US-002** | **VERIFIED** (AC1–AC5 UI + API re-run PASS) |
| **US-007 AC1–AC2** | **VERIFIED** (pytest 67, contract validator 0 failures, live lastSeen advancing 6/6) |
| UX v1.1 c3 fixes (UX-01, UX-05, UX-07, UX-SH-13, UX-SH-16) | **PASS** |
| UX v1.1 UX-02 / UX-SH-12 / UX-SH-17 | **PASS at 360 px; FAIL at 320 px for Felix (pill shown)** → **DEF-004** |
| **Overall c3 re-verification** | **FAIL** — story AC all verified, but the UX-02 fix is incomplete at 320 px (DEF-004, Medium, frontend). Everything else is green. |

### 11.2 Test changes (tests/e2e)

| Change | Why |
|---|---|
| `roles.spec.ts` US-001-AC3: `getByText('Simulation active')` → `[data-testid="simulation-pill"]:visible` with `toHaveCount(1)` + `toHaveText('Simulation active')`, plus `simulation-pill-wide` visible at 1280 px | **DEF-003** fix. The assertion is stricter than before: exactly one visible pill, and the correct slot for the width. |
| `support/axe.ts` (new): shared `axeScan()` (moved out of `a11y.spec.ts`, unchanged rules/tags, report-only) | Reused by the sign-in error state |
| `sign-in.spec.ts` AC2: UX-SH-16 attribute checks (`role=group`, `aria-labelledby`, `aria-describedby`, accessible description "Invalid sign-in"); **axe scan of the error state** while the summary has focus; screenshots `sign-in-error-*` retaken **after** asserting focus on the summary, with focus re-asserted at each width. The wrong password is no longer cleared because clearing it would move focus away. It stays in a masked `type=password` field, and the test asserts that. | UX-01, UX-07. Reuses the existing wrong login, so the login budget stays at 4 per run. |
| `a11y.spec.ts`: + axe on the **empty-submit** state (client validation, no login); + keyboard password toggle (Tab → "Show password" → Enter → "Hide password", type=text → Space → back; no `aria-pressed`/`aria-label`); + skip-link keyboard test | UX-SH-13 (v1.1), UX-05 / UX-SH-16 |
| `support/shell.ts` (new): `expectNarrowHeaderTwoRows` (header ≤ 112 px; user block + Sign out vertically within the brand row; nav row below row 1 and last in the header; Sign out single-line ≥ 44×44; pill visible only in nav row) and `expectNoHorizontalScroll` (lists offending test ids) | UX-02 / UX-SH-12 / UX-SH-17 |
| `roles.spec.ts`: rooms (Emma) screenshots at 1280/360/**320** with header + no-scroll checks at 360/320; new test "devices at 360 and 320 px" (Felix) with `devices-felix-320.png` taken first, then header + cards + no-scroll checks at 360 and 320 | UX-02. I made this a separate test so a layout failure cannot hide the US-001-AC3 result. |
| `support/evidence.ts`: `captureAtWidths(page, name, ready(width), widths = [1280, 360])` | Per-width assertions, 320 px |

**Skip-link test, adjusted to the spec's focus model.** My first version expected the *first* Tab after load to land on the skip link, and it failed. The diagnostic run showed that after load, focus is on the page `h1`. That is required by spec §Focus ("every route change: focus the page h1") and UX-SH-01. /rooms has nothing focusable after the h1, so Tab 1 leaves the document and Tab 2 wraps to the skip link. The test now asserts: h1 focused on load; skip link is the first tabbable element in document order; keyboard Tabs reach the skip link before any header control (actual: `body → Skip to main content`); the link is visibly rendered when focused; Enter focuses `main` without navigating; the next Tab does not go back into the header. See OBS-06.

### 11.3 Commands and actual results

```text
npx playwright test --list                           → 12 tests in 3 files (before adding the separate 320 test)
npx playwright test (02:14:41)                       → 10 passed, 2 failed:
     a11y "first Tab reaches skip link"              → test assumption wrong vs. spec §Focus (h1 focused on load) → test corrected (11.2)
     roles US-001-AC3 (320 px header check inside)   → 11 px horizontal overflow at 320 px → moved to separate test; real defect DEF-004
temporary diagnostic spec (02:16, deleted)          → focus after load = H1 "Rooms"; Tab1 = BODY; Tab2 = skip link;
                                                      at 360: scrollWidth 360 = clientWidth; at 320: scrollWidth 331 vs 320,
                                                      offenders: simulation-pill-narrow / app-simulation-pill / simulation-pill (right = 331.1 px, width 158.2 px)
npx playwright test (02:17:34, final)                 → 13 tests: 12 passed, 1 failed (39.4 s)
     FAILED: roles "UX-02 / UX-SH-12 / UX-SH-17: devices at 360 and 320 px" →
       "devices-felix @320: horizontal overflow px (offenders: simulation-pill-narrow, app-simulation-pill, simulation-pill)  Expected <= 0, Received 11"
       (all 360 px checks and all 320 px header-row checks before the overflow assertion passed)
pwsh tests/e2e/api-checks.ps1 (02:19:12, ≥ 50 s after the last E2E login; rate-limit check needs the window anyway) → 20/20 PASS
     (AC3 lastSeen max age 2.3 s / 3.9 s, advanced 6/6 in 16 s; rate limit codes 401,401,401,429,429,429, Retry-After 60)
cd src/frontend; npx ng test --watch=false             → 12 files, 75 passed, 0 failed
dotnet test src/backend                                → 113 passed (DeviceIntegration 51, Architecture 13, Api 49), 0 failed
src/simulator/.venv/Scripts/python -m pytest src/simulator -q → 67 passed in 1.40 s
   (note: `py -m pytest` with the global Python fails "No module named pytest"; the venv is the documented runner)
py scripts/validate_mqtt_contracts.py                  → valid: 13 passed, invalid: 18 rejected, 6 semantic-skipped, failures: 0 (exit 0)
```

### 11.4 Results by check

| Check | Test | Result |
|---|---|---|
| DEF-003 (locator) | roles.spec US-001-AC3 UI | **PASSED**. DEF-003 is **CLOSED** (test-only fix; the product behaviour was already correct) |
| UX-01 / UX-SH-13 axe of sign-in **error state** | sign-in.spec AC2 → `axe-sign-in-error.json` | **PASSED, 0 violations** |
| UX-SH-13 axe of **empty-submit** state | a11y.spec → `axe-sign-in-empty-submit.json` | **PASSED, 0 violations** |
| axe sign-in / rooms (Emma) / not-permitted (Emma) / devices (Felix) | a11y.spec | **0 / 0 / 0 / 0 violations** |
| UX-SH-16 ErrorSummary semantics | sign-in.spec AC2 | **PASSED** (`role=group`, labelled "There is a problem", description "Invalid sign-in") |
| UX-07 focus on summary in evidence | sign-in.spec AC2 | **PASSED**. Focus is asserted before the scan, after the scan, and at each screenshot width (see OBS-07 for the visible ring) |
| UX-05 / UX-SH-16 password toggle | a11y.spec | **PASSED** ("Show password" ↔ "Hide password", visible text "Show"/"Hide", no `aria-pressed`/`aria-label`, works with Enter and Space) |
| UX-SH-13 skip link | a11y.spec | **PASSED** (see 11.2) |
| UX-02 header ≤ 2 rows, Emma rooms 360/320 | roles.spec | **PASSED** (no pill on rooms; no horizontal scroll) |
| UX-02 / UX-SH-17 header ≤ 2 rows, Felix devices 360 | roles.spec | **PASSED** (pill in nav row, Sign out single line, no horizontal scroll) |
| UX-02 / UX-SH-12 Felix devices 320 | roles.spec | **FAILED**. The header row checks pass (≤ 112 px, 2 rows), but there is **11 px horizontal overflow** and the pill is clipped → **DEF-004** |
| US-002 AC1–AC5, US-001-AC3 (UI + API), US-007 AC1–AC2 | sign-in.spec, roles.spec, api-checks, pytest, validator | **PASSED** (US-002-AC1 sign-in→rooms in ≤ 2 s) |

### 11.5 Defects and observations (c3)

| ID | Severity | Title | Repro | Expected / actual | Owner |
|---|---|---|---|---|---|
| **DEF-003** | — | Outdated `getByText('Simulation active')` locator (2 pill slots) | — | **CLOSED**: locator fixed in `roles.spec.ts`; test PASSED 02:17 | qa-engineer |
| **DEF-004** (proposal) | **Medium** (UX v1.1 requirement UX-02/UX-SH-12; WCAG 1.4.10 Reflow) | "Simulation active" pill overflows the viewport at 320 px in the nav row (Felix, Devices visible) | Sign in as Felix → /admin/devices → viewport 320×800 → `document.documentElement.scrollWidth` = 331 vs `clientWidth` 320; `tests/e2e: npx playwright test -g "devices at 360 and 320"` | Expected no horizontal scroll at 320 (spec §Responsive "no horizontal scroll at 320"). Actual: the nav row holds "Rooms" + "Devices" (`gap-6`) + pill (158 px, `shrink-0`); the pill's right edge is at 331 px and the text is clipped (`devices-felix-320.png`). 360 px is fine. Suggested direction (frontend/UX to decide): smaller nav gap or pill padding below 360 px, or an icon-only pill with an sr-only label. The header must stay ≤ 2 rows. | frontend-developer (UX FYI) |

- **OBS-06** (info, UX) — On load and on every route change, focus goes to the page `h1` (spec §Focus). On pages with nothing focusable after the h1 (e.g. /rooms), a keyboard user reaches the skip link only after Tab leaves the document and wraps (2 Tabs in Chromium). This conforms to the spec and to WCAG 2.4.1. UX may decide whether that is intended.
- **OBS-07** (info) — In `sign-in-error-*.png` the error summary is focused (asserted), but no focus ring is drawn. The submit was a pointer click, and Chromium's `:focus-visible` heuristic hides the ring after programmatic focus that follows a pointer action. Ring visibility after a keyboard (Enter) submit was **NOT_RUN** because it would need an extra login from the 5/min budget. Suggest checking it in the next keyboard-only run.

### 11.6 Evidence (`docs/quality/evidence/ITER-00/`, regenerated 02:17–02:18)
`sign-in-empty-{1280,360}.png`, `sign-in-error-{1280,360}.png` (summary focused, password masked), `rooms-emma-{1280,360,320}.png`, `devices-felix-{1280,360,320}.png` (320 shows the clipped pill), `not-permitted-emma-{1280,360}.png`, `axe-{sign-in,sign-in-empty-submit,sign-in-error,rooms-emma,not-permitted-emma,devices-felix}.json` (all `"violations": []`). No password is visible in any screenshot.

### 11.7 Regression suite status
Accepted regression suite: `tests/e2e` (now 13 tests) + `tests/e2e/api-checks.ps1`. **All previously accepted critical workflows pass (9/9 original tests + 20/20 API checks).** The new UX-02 test at 320 px fails until DEF-004 is fixed. It is intentionally not skipped or weakened. Unit/contract regression: 75 / 113 / 67 / 0 failures.

## 12. Re-verification (c4) — 2026-11-28 02:27–02:35, DEF-004 fix

**Build under test:** stack recreated at 02:2x by the orchestrator with the new frontend image. The DEF-004 fix: below the compact breakpoint the pill shows the visible text "Simulated" via CSS generated content (`::before`, `aria-hidden`), keeps "Simulation active" as sr-only text, and the nav row has `min-w-0`. Tree frozen; QA changed only `tests/e2e/specs/roles.spec.ts` and this report. No containers restarted.

### 12.1 Test changes
The "devices at 360/320" test now runs at **360, 359 and 320 px** (Felix, /admin/devices). At each width it checks:
- header ≤ 2 rows
- device cards are shown
- no horizontal scroll
- **`document.documentElement.scrollWidth ≤ window.innerWidth`**
- the visible pill's left and right edges are inside the viewport
- the pill content is not clipped (`scrollWidth − clientWidth ≤ 0`)
- the pill's DOM text is exactly "Simulation active" and the compact element is `aria-hidden="true"`

The expected mode depends on the width:
- **360 px:** full mode is required (no generated text, visible label "Simulation active" > 50 px wide).
- **320 px:** compact mode is required (`::before` content `"Simulated"`, full label sr-only ≤ 1 px).
- **359 px:** either mode is accepted as long as it fits and is consistent. The mode is recorded (see OBS-08).

Screenshots `devices-felix-360.png` and `devices-felix-320.png` are regenerated by this test, and `devices-felix-1280/360` by US-001-AC3.

### 12.2 Commands and actual results
```text
npx playwright test (02:28:15)  → 12 passed, 1 failed: "compact text @359  Expected "\"Simulated\""  Received "none""
     (scrollWidth/innerWidth, pill-inside-viewport and not-clipped assertions at 359 ran before this one and passed)
curl served styles-NTBOYXLI.css → compact rule is "@media(width<359px)" (Tailwind v4 `max-[359px]` = width < 359 px),
     so at exactly 359 px the FULL pill is shown, and it fits. The test was changed to accept either mode at 321–359 px
     while still requiring "fits / not clipped / accessible text" (OBS-08)
npx playwright test (02:29:59, final) → 13 passed, 0 failed, 0 skipped, 0 flaky (34.8 s)
   pill @360: scrollWidth 360 = innerWidth 360; pill x 181.8–344.0; overflow 0; mode full; label 122.2 px; text "Simulation active"
   pill @359: scrollWidth 359 = innerWidth 359; pill x 180.8–343.0; overflow 0; mode full; label 122.2 px; text "Simulation active"
   pill @320: scrollWidth 320 = innerWidth 320; pill x 209.6–304.0; overflow 0; mode compact ("Simulated"); label sr-only 1 px; text "Simulation active"
   axe: sign-in 0, sign-in-empty-submit 0, sign-in-error 0, rooms-emma 0, not-permitted-emma 0, devices-felix 0 violations
cd src/frontend; npx ng test --watch=false → 12 files, 76 passed, 0 failed
```
Not re-run in c4 (no backend/simulator/contract change; c3 results stand): `dotnet test` 113, simulator pytest 67, contract validator 0 failures, `api-checks.ps1` 20/20.

### 12.3 Verdict (c4)

| Item | Result |
|---|---|
| **US-001** | **VERIFIED** (AC3 UI PASS; AC4 still static only, §10) |
| **US-002** | **VERIFIED** (AC1–AC5 PASS) |
| **US-007 AC1–AC2** | **VERIFIED** (c3 results; unchanged code) |
| UX-02 / UX-SH-12 / UX-SH-17 at 360 / 359 / 320 px | **PASS** |
| **DEF-004** | **CLOSED**: no horizontal scroll at 320 or 359; the full "Simulation active" pill fits at 360; `devices-felix-320.png` shows the compact "SIMULATED" pill fully inside the viewport |
| Regression suite | `tests/e2e` **13/13**, frontend unit 76/76 |
| **Overall c4** | **PASS** |

### 12.4 Observations
- **OBS-08** (info, frontend) — The compact breakpoint is `width < 359px`, not "below 360 px" as described in the fix and in the `COMPACT` code comment. Tailwind v4 compiles `max-[359px]` to `(width < 359px)`. The same applies to the icon-only "Sign out" (`max-[359px]:sr-only`). There is no user impact: at exactly 359 px the full pill fits (measured right edge 343 px). If "below 360" is intended, use `max-[360px]` or `max-xs` with xs = 360px. Owner: frontend-developer (optional).
- OBS-06 and OBS-07 from §11.5 are unchanged.
