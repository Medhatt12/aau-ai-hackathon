# Security Review — SEC-FEAT-001-c2

| Field | Value |
|---|---|
| Reviewer | security-engineer (independent, read-only) |
| Date | 2026-11-28 |
| Scope | Part 1: backend/frontend/simulator fixes. Part 2: `deploy/**`, `.containerignore`, `.gitignore`, README + read-only live checks on the running stack |
| Previous | [SEC-FEAT-001-c1](SEC-FEAT-001-c1.md) |
| Verdict | **APPROVED** for FEAT-001 / ITER-00. Low findings SEC-08…SEC-10 must be fixed or accepted (dated, human/PO) by end of ITER-01 |

## Checks executed
| Check | Result |
|---|---|
| `dotnet test src/backend` | 113 passed |
| `pip-audit` (simulator venv; pytest 9.0.3) | no known vulnerabilities |
| Published ports (`podman ps`/`inspect`) | only `127.0.0.1:8080` (nginx) and `127.0.0.1:1883` (broker); backend not published |
| Container hardening | all non-root, all caps dropped, `no-new-privileges`; broker + simulator read-only root FS |
| Headers via nginx | nosniff, Referrer-Policy same-origin, X-Frame-Options DENY, CSP `frame-ancestors 'none'` |
| CSRF via nginx | logout `text/plain` → 415; foreign Origin → 403 |
| Broker client id = username | confirmed in broker logs |
| Live logs PII | 0 matches for emails/names/passwords/cookie |

## Finding status
| ID | Status | Evidence |
|---|---|---|
| SEC-01 | RESOLVED | `SecretPolicy` + startup tests; `.env.example` placeholders empty; `new-env.*` 32-char CSPRNG |
| SEC-02 | RESOLVED | KnownProxyNetworks; nginx `X-Forwarded-For $remote_addr` (overwrite); compose trust + subnet 10.89.10.0/24; `ForwardedHeadersTests` |
| SEC-03 | RESOLVED | `use_username_as_clientid true`; acl-smoke (d) uses distinct users |
| SEC-04, SEC-05, SEC-07 | RESOLVED | `SessionLifecycleTests`, `ErrorHandlingTests` |
| SEC-06 | RESOLVED | `.gitignore` updated; `cj.txt` removed by orchestrator |
| I-5 (frontend non-POST JSON), CR-01 | RESOLVED | interceptor + auth.service specs |

## New findings
| ID | Severity | Location | Issue | Required change | Owner |
|---|---|---|---|---|---|
| SEC-08 | Low | `deploy/nginx/default.conf.template` | CSP lacks `default-src`/`script-src`/`connect-src`/`object-src`/`base-uri` (SEC-REQ-22) | Full same-origin CSP; disable Angular critical-CSS inlining or use autoCsp; smoke header check | devops + angular-developer |
| SEC-09 | Low | backend/simulator/frontend Containerfiles | `dotnet/sdk:10.0`, `aspnet:10.0`, `python:3.14-slim`, `node:24.22.3-slim` not digest-pinned (SEC-REQ-24) | Pin `@sha256:` or dated exception | devops |
| SEC-10 | Low | `deploy/compose.yaml` frontend | nginx not `read_only` (SEC-REQ-25) | `read_only: true` + tmpfs `/tmp`, `/var/cache/nginx`, `/etc/nginx/conf.d` | devops |

Informational: I-1 all compose containers are trusted proxies (separate nginx↔backend network later); I-2 SEC-REQ-25 wording vs loopback 1883; I-3 passwords visible via `podman inspect` (use podman secrets before shared deployment); I-4 tmpfs `U` option correct; **I-5 `acl-smoke` stops backend + simulator — never run during a live demo/QA**; I-6 `/health/ready` public by contract; I-7 `stale_boot` rejects after restart expected — QA confirm recovery.
