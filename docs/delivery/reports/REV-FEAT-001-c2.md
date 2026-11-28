# Code Review — REV-FEAT-001-c2

| Field | Value |
|---|---|
| Reviewer | code-reviewer (independent, read-only) |
| Date | 2026-11-28 |
| Scope | Fix verification CR-01…CR-08 + I-5; correctness cross-check of SEC-01/02/04/05/07; first review of `deploy/**`, `.containerignore`, root README |
| Previous | [REV-FEAT-001-c1](REV-FEAT-001-c1.md) |
| Verdict | **APPROVED** (0 BLOCKER/CRITICAL/MAJOR; 3 MINOR + 4 INFO new) |

## Checks executed
| Command | Result |
|---|---|
| `dotnet test src/backend` | 113/113 (DeviceIntegration 51, Architecture 13, Api 49) |
| `python -m pytest src/simulator -q` | 67 passed (pytest 9.0.3) |
| `npx ng test --watch=false` | 66 passed (10 files) |
| `curl /health/ready` via nginx; `/api/v1/devices` unauthenticated | 200 JSON + headers; 401 |

## c1 findings
| ID | Status |
|---|---|
| CR-01, CR-02, CR-03, CR-04, CR-05, CR-07, CR-08, CR-09, I-5 | RESOLVED (tests added; see agent evidence) |
| CR-06(a) | RESOLVED (`Ready_returns_503_with_sqlite_unhealthy_when_the_database_is_unavailable`) |
| CR-06(b) | DEFERRED — adapter state transitions covered only by live broker-stop check (QA T08) → ITER-01 |
| N-1 (security, formatting) | open → c3 |

## New findings
| ID | Severity | Location | Issue | Owner | Disposition |
|---|---|---|---|---|---|
| CR-10 | MINOR | Identity migration regenerated (new ID) | Old DBs fail on start; READMEs lack reset note; never regenerate committed migrations | dotnet-developer, devops | c3 (docs) |
| CR-11 | MINOR | `deploy/scripts/start.*` | `podman-compose up` unbounded | devops | c3 |
| CR-12 | MINOR | root/deploy README | No sign-in instructions / PATH prerequisite | devops | c3 |
| CR-13 | INFO | compose `SpacePulse__Mqtt__ClientId` | ineffective with `use_username_as_clientid` | devops | c3 (comment) |
| CR-14 | INFO | compose backend healthcheck | new .NET process every 5 s | devops | ITER-01 |
| CR-15 | INFO | nginx `index.html` | no `Cache-Control: no-cache` | devops | ITER-01 (with SEC-08/10 nginx change) |
| CR-16 | INFO | simulator image | transitive Python deps unpinned (no hashed lock) | python-developer / devops | ITER-01 |
