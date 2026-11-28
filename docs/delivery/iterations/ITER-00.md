# ITER-00 — Executable foundation

| Field | Value |
|---|---|
| Time box | ~25 developer-hours (orchestrator delivery estimate, incl. review/QA/integration) — calendar dates pending DEC-001 |
| Profile | hackathon |
| Status | BLOCKED on human actions (CI first run, `.env.example` commit, US-002 sign-off) — increment INTEGRATED; see [delivery report](../reports/ITER-00-delivery-report.md) |

## Goal (demo sentence)
"One command starts the whole SpacePulse stack; it reports healthy; Emma signs in and sees the seeded rooms (7, per [seed-data.md](../../architecture/seed-data.md)); Felix sees the 6 SIMULATED devices' last-seen updating."

Scope decisions at iteration start (2026-11-27): read-only room list (R1) moved from stretch into committed scope (required by US-002-AC1 v2); FacilityManager-only `GET /api/v1/devices` (D1, rest-api-v1 §6 changelog) is the ITER-00 403 target for US-002-AC4 and the evidence for US-001-AC3; minimal `/admin/devices` page per [sign-in-and-app-shell.md](../../ux/specs/sign-in-and-app-shell.md).

## Committed scope
| Story | Value rationale | Size | Mode | Evidence class |
|---|---|---|---|---|
| US-001 Executable walking skeleton (enabler) — AC1–AC6 | Unblocks every iteration; retires RISK-001/002 | L | standard | SIMULATED (heartbeat) |
| US-002 Demo sign-in with seeded users and roles — AC1–AC5 | First user-observable behaviour; backend authZ baseline | S | **critical** (authN/authZ, CSRF filter per ADR-0007) | N/A |
| US-007 Device simulator — **AC1, AC2 only** (heartbeat/status + contract-valid telemetry for 6 rooms) | Feeds US-001-AC3; contract conformance from day one | S | standard | SIMULATED |

US-007-AC3/AC4 (deterministic scenarios, offline step) move to ITER-02, where the ghost-booking scenario needs them.

## Stretch (only after committed items are VERIFIED)
- Read-only room list page with seeded rooms (precursor of US-003).

## Tasks
| Task | Description | Agent | Allow-list | Depends on | Est. h | Status |
|---|---|---|---|---|---|---|
| ITER-00-T01 | Move MQTT JSON Schemas + example fixtures out of contract pages into machine-readable files; schema validation script | iot-engineer | `docs/architecture/contracts/schemas/**`, `docs/architecture/contracts/fixtures/**`, `docs/architecture/contracts/mqtt-*.md` (link updates) | — | 1.5 | NOT_STARTED |
| ITER-00-T02 | Backend skeleton: solution per [guidelines.md](../../architecture/guidelines.md) (Host, BuildingBlocks, Identity, Rooms, DeviceIntegration), health live/ready, seeded users + cookie auth + global JSON/Origin filter, seeded 6 rooms, MQTT adapter updating device last-seen, architecture tests | dotnet-developer | `src/backend/**` | T01 (schemas) | 8 | NOT_STARTED |
| ITER-00-T03 | Angular workspace, `.nvmrc` (Node LTS per ADR-0008), Tailwind tokens from [design-system.md](../../ux/design-system.md), sign-in, app shell with user/role, connection banner, SIMULATED badge component | angular-developer | `src/frontend/**` | — | 4 | NOT_STARTED |
| ITER-00-T04 | Python simulator package: per-device heartbeat/status (LWT) + telemetry per `mqtt:*@v1`, 6-room baseline config, pytest schema conformance | python-developer | `src/simulator/**` | T01 | 3 | NOT_STARTED |
| ITER-00-T05 | Compose stack (broker, backend, frontend, simulator), Containerfiles (non-root), Mosquitto config + ACL template + password generation from env, `.env.example`, `wait-healthy` polling scripts, broker ACL smoke test | devops-engineer | `deploy/**`, `.env.example`, root `README.md` start section | T02–T04 Containerfile inputs (sequenced last) | 4 | NOT_STARTED |
| ITER-00-T06 | CI: build + unit/integration tests for backend, frontend, simulator; compose smoke job; secret scan | devops-engineer | `.github/workflows/ci.yml` | T05 | 2 | NOT_STARTED |
| ITER-00-T07 | Independent reviews: code (all), security (auth, CSRF filter, broker ACL, secrets), UX (sign-in + shell) | code-reviewer, security-engineer, ux-designer | read-only | T02–T06 | 1.5 | NOT_STARTED |
| ITER-00-T08 | QA verification of US-001/US-002/US-007 AC | qa-engineer | `tests/e2e/**`, `docs/quality/**` | T07 | 1 | NOT_STARTED |
| ITER-00-T09 | Integration validation (clean clone → start → healthy → sign-in → heartbeat) | integration-engineer | `docs/integration/**` | T08 | 1 | NOT_STARTED |

Parallelism: T02, T03, T04 run in parallel (disjoint allow-lists) after T01; T05/T06 by devops after. Total dev ≈ 22.5 h + verification ≈ 3.5 h ≈ **26 h**.

## Integration checkpoints
1. After T02+T04: backend receives simulator heartbeat via local Mosquitto.
2. After T05: `podman compose up -d` + `wait-healthy` green.
3. After T06: CI green on the branch.

## Gate plan
| Story | A | B | C | D | E | F | G |
|---|---|---|---|---|---|---|---|
| US-001 | PO spec ✔ | ADR-0002..0009 (Proposed → need approval) | build/tests/CI | code + security | QA | INT | PO |
| US-002 | ✔ | ADR-0007 + threat model (critical) | ✔ | code + security + UX | QA incl. 401/403/415/Origin negatives | INT | PO + human sign-off (critical) |
| US-007 (AC1–2) | ✔ | mqtt contracts | pytest + schema | code | QA | INT | PO |

## Regression scope
None yet (first increment). From ITER-01 on: health, sign-in, heartbeat smoke.

## Risks and fallbacks
| Risk | Fallback |
|---|---|
| RISK-001 podman-compose `up --wait` hangs; 2 GiB machine memory | Poll health; raise Podman machine to 4 GiB (human action) |
| RISK-002 Node 23 non-LTS | Pin LTS via `.nvmrc` + CI (ADR-0008) |
| Testcontainers + Podman unverified | Broker-level tests in compose smoke only |

## Demo plan
Clean clone → `.env` from example → start command → health page green → sign in as Emma → shell shows name/role + room list → Emma cannot open Devices (403) → sign in as Felix → Devices page shows 6 SIMULATED devices with last-seen ticking.

