# Code Review — REV-FEAT-001-c1

| Field | Value |
|---|---|
| Reviewer | code-reviewer (independent, read-only) |
| Date | 2026-11-28 |
| Scope | ITER-00: `src/backend/**`, `src/frontend/src/**`, `src/simulator/**`, `scripts/validate_mqtt_contracts.py` (excl. `deploy/**`) |
| Verdict | **APPROVED** (0 BLOCKER/CRITICAL/MAJOR; 6 MINOR, 3 INFO tracked into correction cycle c2) |

## Checks executed
| Command | Result |
|---|---|
| `dotnet test src/backend` | 91/91 passed (DeviceIntegration 51, Architecture 13, Api 27) |
| `python -m pytest src/simulator -q` | 61 passed |
| `npx ng test --watch=false` (Node 24.22.3) | 52 passed (8 files, Vitest 5.1.2) |
| `python scripts/validate_mqtt_contracts.py` | 13 valid passed, 18 invalid rejected, 6 semantic-skipped, 0 failures |

## Findings
| ID | Severity | Location | Issue | Owner |
|---|---|---|---|---|
| CR-01 | MINOR | `frontend/.../auth.service.ts` | Login maps 400/403/415 to "Invalid sign-in" (misleads on origin misconfig) | angular-developer |
| CR-02 | MINOR | `rooms-page.ts`, `app-shell.ts` | No spec for US-002-AC1 visible behaviour (room list, name/role, Devices nav) | angular-developer |
| CR-03 | MINOR | Identity migration `UserSession.CreatedAtUtc` | `DateTimeOffset` stored as TEXT; ADR-0004 requires INTEGER ticks/unix-ms | dotnet-developer |
| CR-04 | MINOR | `IdentityInitializer.cs`, session validation | Removed users / role changes not applied to existing sessions (= SEC-04) | dotnet-developer |
| CR-05 | MINOR | simulator `config.py` | Telemetry default exactly 10 s (AC limit) | python-developer |
| CR-06 | MINOR | `HealthTests.cs`, `MqttAdapterService.cs` | No sqlite-unhealthy test; adapter state transitions untested | dotnet-developer |
| CR-07 | INFO | `DeviceIngestionPipeline.cs` | `Retained` unused (correct for ITER-00) — add ITER-01 comment | dotnet-developer |
| CR-08 | INFO | simulator `device.py` | seq assign/publish race across threads | python-developer |
| CR-09 | INFO | `Program.cs` / compose | `TrustForwardedHeaders` must be set behind nginx (= SEC-02) | devops |

Verified correct: REST shapes A1–A3/R1/D1, ProblemDetails, health §4, ADR-0007 cookie/CSRF/revocation, module boundaries (arch tests), thread-safety of device state, Unknown never shown as Online, ingestion order per contract, PII-free logging, simulator LWT/retain/seq/schema validation, assertion quality of tests.

UX note: rooms page summary shows "7 rooms" (correct per seed-data.md); spec copy example says "6 rooms" → ux-designer to update example.
