# Delivery Report — ITER-00 Executable foundation

| Field | Value |
|---|---|
| Iteration | ITER-00 |
| Feature | FEAT-001 (US-001, US-002) + US-007 AC1–AC2 |
| Mode / profile | standard (US-002 critical) / hackathon |
| Date | 2026-11-28 |
| Result | **US-002 ACCEPTED (PO; human sign-off pending)**, **US-007 AC1–2 ACCEPTED (SIMULATED)**, **US-001 BLOCKED** (AC4 first CI run + AC5 `.env.example` commit need human action) |

## Delivered increment
One command (`deploy/scripts/start.ps1`) builds and starts broker (Mosquitto, per-device ACL), backend (.NET 10 modular monolith: Identity, Rooms, DeviceIntegration; SQLite; cookie auth + CSRF filter + rate limit; MQTT ingestion with JSON-Schema validation), frontend (Angular 22 via nginx) and the device simulator (6 SIMULATED devices). Users sign in (Emma/Ben Employee, Felix Facility manager), see the 7 seeded rooms; Felix sees the 6 simulated devices with live last-seen; Emma gets "Not permitted".

## Agents invoked (actual)
product-owner (readiness, acceptance), architect (Gate B), ux-designer (spec, 2 reviews, spec v1.1/v1.2), iot-engineer (schemas/validator/contract pages), dotnet-developer (T02 + c2/c3), angular-developer (T03 + c2/c3 + DEF-004), python-developer (T04 + c2), devops-engineer (T05a/b, T06, c3, DEF-002), code-reviewer (c1, c2), security-engineer (c1, c2), qa-engineer (T08 + c3/c4), integration-engineer (T09 + re-validation). Several first attempts stalled/interrupted and were relaunched narrower (RISK-004).

## Gates
| Gate | Status | Evidence |
|---|---|---|
| A Product readiness | PASSED | FEAT-001 v2.1 |
| B Architecture | PASSED | rest-api-v1 (D1, health §4), [seed-data.md](../../architecture/seed-data.md), ADR-0007 revision |
| C UX readiness | PASSED | [sign-in-and-app-shell.md](../../ux/specs/sign-in-and-app-shell.md) v1 → v1.2 |
| C Build/tests | PASSED | backend 113, frontend 76, simulator 67, contracts 0 failures, E2E 13/13, API checks 20/20 |
| D Independent review | PASSED | [REV c2](REV-FEAT-001-c2.md) APPROVED, [SEC c2](SEC-FEAT-001-c2.md) APPROVED, [UXR c2](UXR-FEAT-001-c2.md) APPROVED |
| E QA | PASSED (US-001-AC4 NOT_RUN) | [QA report](../../quality/ITER-00-qa-report.md) |
| F Integration | PASSED — INTEGRATED | [integration report](../../integration/ITER-00-integration-report.md) |
| G Product acceptance | US-002 ACCEPTED (human sign-off pending, critical); US-007 AC1–2 ACCEPTED; US-001 BLOCKED | FEAT-001 acceptance record, [backlog](../../product/backlog.md) |

## Key measurements
Start with images present 42–58 s (target ≤ 90 s); full start incl. cached rebuild 62–90 s; broker stop → `/health/ready` 503 in ≤ 1.3 s, recovery ≤ 2.9 s; sign-in → rooms 334–862 ms; simulator restart → devices Online in 3.5 s; logs: 0 PII/secret matches; axe 0 violations (6 scans).

## Human actions
| ID | Action |
|---|---|
| HUMAN-T03 | `.env.example` created by human ✔ — commit it (placeholders only; content provided by orchestrator) |
| HUMAN-T04 | Authorize commit + push so `.github/workflows/ci.yml` runs once (US-001-AC4); verify unverified action SHAs / gitleaks version on first run |
| HUMAN-T05 | Critical-mode sign-off of US-002 (sign-in, roles, sign-out) |

## Carry-over to ITER-01
SEC-08 CSP, SEC-09 image digests, SEC-10 nginx read-only (due before ITER-01 acceptance); UX-08 role truncation; CR-06(b) MQTT adapter state tests; UX-SH-11/18 live outage E2E; CR-14/15/16; DEF-001 runbook `-NoBuild`; OBS-05 Data Protection key persistence decision; record package versions in technology-baseline.

## Demo instructions
1. Prerequisites: Podman 5.x machine running; `podman-compose` on PATH (`%APPDATA%\..\Local\Programs\Python\Python314\Scripts`); `.env` created via `pwsh deploy/scripts/new-env.ps1`.
2. `pwsh deploy/scripts/start.ps1 -NoBuild` (or without `-NoBuild` after code changes) → "SpacePulse is up after N s".
3. Open http://localhost:8080/health/ready → Healthy.
4. http://localhost:8080 → sign in `emma@spacepulse.local` (password `SPACEPULSE_DEMO_PASSWORD_EMMA` from `.env`) → "Emma · Employee", 7 rooms; open `/admin/devices` → "Not permitted"; try a wrong password → "Invalid sign-in".
5. Sign out, sign in as `felix@spacepulse.local` → Devices: 6 devices labelled SIMULATED, Online, last-seen ticking.
6. Optional: `podman stop spacepulse_broker_1` → health 503 / devices go Offline after 30 s; `podman start spacepulse_broker_1` → recovers. Never run `acl-smoke` during a demo.
