# Security Review — SEC-FEAT-001-c1

| Field | Value |
|---|---|
| Reviewer | security-engineer (independent, read-only) |
| Date | 2026-11-28 |
| Scope | ITER-00: `src/backend/**` (Host, Identity, DeviceIntegration, tests), `src/frontend/src/app/core/**`, `proxy.conf.json`, `src/simulator/src/**`, `deploy/mosquitto/**`, `deploy/scripts/acl-smoke.*`. Containerfiles/nginx/compose excluded (in progress) → cycle c2 |
| Verdict | **CHANGES_REQUIRED** (no Critical/High) |

## Checks executed
| Check | Result |
|---|---|
| `dotnet test src/backend` | 91/91 passed |
| `dotnet list src/backend package --vulnerable --include-transitive` | no vulnerable packages |
| `npm audit --omit=dev --audit-level=high` (src/frontend) | 0 vulnerabilities |
| `pip-audit` (simulator) | NOT_RUN (time box) → c2 |
| Secret scan (rg over `src/`, `deploy/`; git check-ignore) | no real secrets; `.env*` files not opened (content policy) |
| Auth fallback policy, enumeration/timing, session revocation, cookie flags, CSRF filter, ProblemDetails, MQTT ingress order, broker ACL, PII logging, frontend storage/XSS sinks | OK (details in agent report) |

## Findings
| ID | Severity | Location | Issue | Required change | Owner |
|---|---|---|---|---|---|
| SEC-01 | Medium | `Identity/Application/DemoUsersOptions.cs` | Startup accepts short/placeholder passwords (SEC-REQ-01 requires ≥ 12 chars, no placeholders) | Validate length ≥ 12 + hard-coded placeholder deny-list for demo users and MQTT password; startup test | dotnet-developer |
| SEC-02 | Medium | `Host/Security/SecurityServiceCollectionExtensions.cs`; `Program.cs` | Forwarded headers: default → single rate-limit bucket behind nginx (lockout DoS); `TrustForwardedHeaders=true` clears known proxies → XFF spoofing bypasses login rate limit | Configure `KnownIPNetworks`/`KnownProxies` from config; nginx overwrites `X-Forwarded-For $remote_addr`; compose sets trust + backend port unpublished; tests for untrusted/trusted XFF | dotnet-developer + devops |
| SEC-03 | Medium | `deploy/mosquitto/mosquitto.conf` | Client id not bound to username → session takeover/DoS of backend client | `use_username_as_clientid true`; rework ACL smoke (d) | devops |
| SEC-04 | Low | `Identity/Application/IdentityInitializer.cs` | Users removed from config stay active; password/role change does not revoke sessions | Disable removed users; revoke sessions on hash/role change | dotnet-developer |
| SEC-05 | Low | `AuthService.cs`, `IdentityEndpoints.cs` | Re-login doesn't revoke old session; no absolute lifetime/purge | Revoke incoming session on login; purge > 8 h | dotnet-developer |
| SEC-06 | Low | `.gitignore`; untracked `cj.txt` | `.env.*` variants and cookie jars not ignored | Ignore `.env.*` (`!.env.example`), cookie jars; delete `cj.txt` | devops / orchestrator |
| SEC-07 | Low | `src/backend/tests/SpacePulse.Api.Tests` | No forced-500 ProblemDetails test (SEC-REQ-09) | Add test | dotnet-developer |

Informational (carry forward): I-1 SignalR negotiate vs CSRF filter (ITER-02); I-2 align SEC-REQ-05 text (Origin only); I-3 pattern ACL applies to backend/health users (noise only); I-4 no persisted Data Protection keys (restart signs out); I-5 interceptor only adds JSON to POST; I-6 payload copy before size check (bounded by broker).

## Privacy
Only user GUID/device IDs in logs (tested). No raw audio/video. Session retention → SEC-05.
