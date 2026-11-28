# SpacePulse E2E & acceptance checks (QA)

Browser E2E (Playwright, Chromium only) plus an API-level acceptance script. Both run **against an already
running stack** (`deploy/scripts/start.ps1`, app at <http://localhost:8080>); they never start/stop services.

| File | Covers |
|---|---|
| `specs/sign-in.spec.ts` | US-002-AC1 (≤ 2 s to rooms + name/role + 7 rooms), AC2 ("Invalid sign-in", no session), AC3 (deep link → sign-in, 401s), AC5 (sign-out, old-cookie replay → 401) |
| `specs/roles.spec.ts` | US-002-AC4 UI (Emma: Not permitted, no Devices nav, API 403), US-001-AC3 UI (Felix: 6 SIMULATED devices Online, last seen advancing, exactly one visible "Simulation active" pill) + screenshots; UX-02/UX-SH-12/17: header ≤ 2 rows and no horizontal scroll at 360/320 px (rooms Emma, devices Felix) |
| `specs/a11y.spec.ts` | axe-core WCAG 2.x A/AA scans of sign-in, sign-in empty-submit, rooms, not-permitted and devices. These are **report only**: they write `axe-*.json` and never fail on violations. Also keyboard checks that do assert: the skip link (UX-SH-13) and the password toggle name "Show/Hide password" (UX-SH-16) |
| `api-checks.ps1` | curl checks: 401s, 403, Felix /devices twice ≥ 15 s apart, logout + old-cookie replay, 415/403 CSRF, login rate limit 429 + Retry-After |

Evidence (screenshots at 1280 px and 360 px, axe JSON) is written to `docs/quality/evidence/ITER-00/`.

## Credentials — environment variables only

Passwords are **never** stored in this folder, in screenshots, traces or reports. Provide them as env vars:

| Variable | Used for |
|---|---|
| `SPACEPULSE_DEMO_PASSWORD_EMMA` | Emma (Employee) |
| `SPACEPULSE_DEMO_PASSWORD_FELIX` | Felix (FacilityManager) |
| `SPACEPULSE_BASE_URL` (optional) | default `http://localhost:8080` |

Playwright tracing/video/auto-screenshots are disabled (they could capture typed credentials). Password fields
are masked in evidence screenshots. Global setup stores Emma's and Felix's session cookies in `.auth/`
(git-ignored); global teardown logs both sessions out server-side and deletes the folder.

## Run (PowerShell 7)

```powershell
# once
cd tests/e2e
npm ci
npx playwright install chromium

# each run — set the two password env vars in your shell first (e.g. dot-source your local secrets script)
npx playwright test                 # 13 tests, 1 worker, ~40 s, 4 logins
pwsh ./api-checks.ps1               # from repo root: pwsh tests/e2e/api-checks.ps1
```

**Login rate limit:** the backend allows 5 logins / min per client IP. The Playwright suite uses 4 logins
(2 in global setup, 2 in the UI tests); `api-checks.ps1` uses 2 valid + up to 6 wrong logins on purpose to
trigger 429. Wait ≥ 60 s between the two commands and after `api-checks.ps1` before signing in again.
Use `-SkipRateLimit` to skip the 429 part.
