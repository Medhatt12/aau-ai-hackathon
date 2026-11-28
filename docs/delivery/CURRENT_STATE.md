# Current Delivery State

```yaml
current_iteration: ITER-00
active_feature: FEAT-001
delivery_mode: standard (US-002 critical)
profile: hackathon
delegation_mode: subagents
status: BLOCKED
last_updated: 2026-11-28
next_action: "Human: commit .env.example + authorize push for first CI run (HUMAN-T04), sign off US-002 (HUMAN-T05). Then PO re-accepts US-001 and ITER-00 closes; start ITER-01 with carry-over items (see ITER-00 delivery report)."
```

ITER-00 result: [ITER-00-delivery-report.md](reports/ITER-00-delivery-report.md) — increment INTEGRATED and demonstrable; gates A–F PASSED; Gate G: US-002 ACCEPTED (human sign-off pending), US-007 AC1–2 ACCEPTED, US-001 BLOCKED on AC4 (CI never run — no push authorized) and AC5 (`.env.example` not yet committed).

## Product initialization (INIT)
Mode: **standard**, documentation only (gates C–F NOT_APPLICABLE: no code). Consolidated report: [INIT-product-initialization.md](reports/INIT-product-initialization.md).

| Task | Agent | Output area | Status |
|---|---|---|---|
| INIT-T01 Product discovery, backlog, MVP | product-owner | `docs/product/**` | READY_FOR_REVIEW |
| INIT-T02 Architecture, ADRs, contracts | architect | `docs/architecture/**` | READY_FOR_REVIEW (attempt 2; c1 security findings resolved) |
| INIT-T03 UX direction, design system | ux-designer | `docs/ux/**` | READY_FOR_REVIEW |
| INIT-T04 E84 capabilities, hardware strategy | embedded-engineer | `docs/hardware/*.md` | READY_FOR_REVIEW (offline; all capabilities UNVERIFIED) |
| INIT-T05 Edge AI feasibility | edge-ai-engineer | `docs/hardware/models/**` | READY_FOR_REVIEW (draft) |
| INIT-T06 MQTT contracts, simulation strategy | iot-engineer | `contracts/mqtt-*`, `docs/hardware/device-communication-and-simulation.md` | READY_FOR_REVIEW (c2: remove peopleBand) |
| INIT-T07 Threat model, security requirements | security-engineer | `docs/security/**` | READY_FOR_REVIEW |

Delegation notes: subagents cannot create directories (orchestrator pre-creates folders); web fetches by hardware agents hung twice (run hardware research offline or by the human).

## Product objectives and approved scope
**Proposed, not yet approved.** Vision: [vision.md](../product/vision.md). MVP: [mvp-scope.md](../product/mvp-scope.md). Backlog: [backlog.md](../product/backlog.md). Roadmap re-baselined with delivery estimates in the [INIT report](reports/INIT-product-initialization.md#estimation-re-baseline-orchestrator).

## Iterations (proposed)
| Iteration | Plan | Status |
|---|---|---|
| ITER-00 Executable foundation | [ITER-00.md](iterations/ITER-00.md) | BLOCKED — integrated + verified; awaiting human CI push, `.env.example` commit, US-002 sign-off |
| ITER-01 First booking workflow + HW spike | [ITER-01.md](iterations/ITER-01.md) | NOT_STARTED |

## Completed tasks
| Task | Evidence |
|---|---|
| Multi-agent engineering ecosystem established | [ADR-0001](../architecture/decisions/ADR-0001-adopt-copilot-multi-agent-ecosystem.md) |
| Product initialization artifacts produced by specialists | [INIT report](reports/INIT-product-initialization.md); `node scripts/validate-agent-ecosystem.mjs` PASSED (174 files, 0 warnings) |

## Agent assignments
| Task | Agent | Status |
|---|---|---|
| ITER-00-PO1 Product readiness (Gate A) | product-owner | DONE — FEAT-001 v2.1: AC1 room list (7 seeded rooms), AC4 403 target = D1 `/devices`, AC3 via D1, AC2 health JSON, AC6 pragmatic log retention |
| ITER-00-A1 Architecture validation (Gate B) | architect | DONE — Gate B PASSED: D1 + health §4 in rest-api-v1, [seed-data.md](../architecture/seed-data.md), ADR-0007 cookie revision note, guidelines §9 versions |
| ITER-00-UX1 UX spec (Gate C) | ux-designer | DONE — [sign-in-and-app-shell.md](../ux/specs/sign-in-and-app-shell.md) |
| ITER-00-T01 MQTT schemas + validator | iot-engineer | DONE — validator (`py scripts/validate_mqtt_contracts.py`: 13 valid passed, 18 invalid rejected, 6 semantic-skipped, 0 failures); contract pages link schemas (T01c); status/telemetry contracts Accepted |
| ITER-00-T05a Broker foundation | devops-engineer | DONE — broker healthy, ACL smoke 10/10 PASS; `.env.example` blocked by content-exclusion policy → HUMAN-T03 |
| ITER-00-T02 Backend skeleton | dotnet-developer | DONE — c3; 113 tests (orchestrator-verified); README |
| ITER-00-T03 Frontend skeleton | angular-developer | DONE — c3 + DEF-004; 76 unit tests; Angular 22.3.0, Tailwind 4.3.5, Vitest 5.1.2 |
| ITER-00-T04 Simulator | python-developer | DONE — c2; 67 tests; pip-audit clean (pytest 9.0.3) |
| ITER-00-T05b Full compose stack | devops-engineer | DONE — c3 + DEF-002 (`--force-recreate` verified live). DEF-005 (2026-11-28, human-reported): `start/stop.ps1` failed when podman-compose is not on PATH → orchestrator small fix `deploy/scripts/resolve-compose.ps1` (PATH, then Python Scripts dirs); verified in fresh `pwsh` (start 38.6 s). Pending independent code review in ITER-01 |
| ITER-00-T06 CI workflow | devops-engineer | READY_FOR_REVIEW — `.github/workflows/ci.yml` + `.gitleaks.toml` parse; never executed (no push authorized) → HUMAN-T04 |
| ITER-00-T07 Reviews | code-reviewer, security-engineer, ux-designer | DONE — [REV c2](reports/REV-FEAT-001-c2.md), [SEC c2](reports/SEC-FEAT-001-c2.md), [UXR c2](reports/UXR-FEAT-001-c2.md) all APPROVED |
| ITER-00-T08 QA | qa-engineer | DONE — VERIFIED (US-001-AC4 NOT_RUN); [QA report](../quality/ITER-00-qa-report.md) |
| ITER-00-T09 Integration | integration-engineer | DONE — INTEGRATED; [integration report](../integration/ITER-00-integration-report.md) |
| ITER-00-G Product acceptance | product-owner | US-002 ACCEPTED (human sign-off pending), US-007 AC1–2 ACCEPTED, US-001 BLOCKED (AC4/AC5) |
| INIT-T04-c1 Live Lab hardware strategy | embedded-engineer | READY_FOR_REVIEW — [hardware-strategy.md](../hardware/hardware-strategy.md): Level A (vendor radar example verified remotely, 3–5 h, HW-REMOTE capability evidence only) / Level B (remote board publishes mqtt:telemetry@v1, +14–18 h, needs internet-reachable broker = security change) |

## Open review findings
None blocking. Carry-over (Low/Minor/Info) to ITER-01: SEC-08, SEC-09, SEC-10, UX-08, CR-06(b), CR-14, CR-15, CR-16, DEF-001 (runbook), OBS-05; SEC informational I-1…I-7.

## Test evidence
| Component | Command | Result (final, 2026-11-28) |
|---|---|---|
| Backend | `dotnet test src/backend` | 113 passed |
| Frontend | `npx ng test --watch=false` (Node 24.22.3) | 76 passed |
| Simulator | `src/simulator/.venv/Scripts/python -m pytest src/simulator -q` | 67 passed |
| Contracts | `py scripts/validate_mqtt_contracts.py` | 0 failures |
| E2E | `cd tests/e2e; npx playwright test` | 13/13 (axe 0 violations) |
| API checks | `tests/e2e/api-checks.ps1` | 20/20 |
| Broker ACL | `deploy/scripts/acl-smoke.ps1` | 11/11 PASS |
| Dependencies | `dotnet list package --vulnerable`; `npm audit`; `pip-audit` | 0 vulnerable |
| CI | `.github/workflows/ci.yml` | NOT_RUN (no push authorized) |

## Open issues and risks
| ID | Description | Owner |
|---|---|---|
| RISK-001 | `podman compose up --wait` unreliable (poll health). Memory: `podman machine set --memory` unsupported for WSL machines; actual WSL VM has 7.5 GiB (`free -m`, 2026-11-28) → memory concern retired. Testcontainers+Podman unverified. | devops-engineer |
| RISK-002 | Node.js 23 non-LTS — mitigated: portable Node 24.22.3 LTS (`%LOCALAPPDATA%\node-lts`), `.nvmrc` + `engines` pinned. | devops-engineer |
| RISK-003 | No E84 kits. Only remote Infineon Live Lab (HW-REMOTE) is possible; flashing custom firmware, network reachability to our broker and slot availability are UNVERIFIED. Default demo is SIMULATED. | embedded-engineer / human |
| RISK-004 | Subagent hangs observed (2026-11-27): agents stalled (a) on web fetches and (b) after receiving a `write_agent` message while still running. Mitigations: no web tools for subagents (orchestrator fetches facts), never steer running agents, small time-boxed assignments, cancel + relaunch narrow task when no file changes for ~10 min. Subagents cannot create directories (orchestrator pre-creates). | orchestrator |
| RISK-005 | Estimate gap: PO story estimates exclude scaffolding/review/QA/integration; delivery estimate ≈ 1.5× (80 h band ≈ 118 h). | orchestrator / product-owner |
| RISK-006 | SQLite write contention under concurrent bookings + telemetry (ADR-0004 mitigations; concurrency test gate). | dotnet-developer |
| RISK-007 | Plain MQTT on demo LAN (TM-09) — accepted for demo only with compensating controls (threat-model ruling a). | security-engineer / human |

## Resolved decisions (human, 2026-11-27)
| ID | Decision |
|---|---|
| DEC-001 | Accepted planning capacity ~80 developer-hours → commit ITER-00…ITER-02 + hardening; ITER-03 is stretch. |
| DEC-002 | Accepted: simulated-only MVP if hardware path fails, labelled SIMULATED. |
| DEC-003 / DEC-004 | Accepted: single organization; seeded demo users, env-configured passwords, cookie auth. |
| DEC-006…DEC-009 | Accepted: Unknown → no auto-release ("Unconfirmed"); Unknown → Comfort; demo timers shown in UI; penalties behind flag until appeal VERIFIED. |
| DEC-010 | Accepted: ADR-0003…ADR-0009. |
| DEC-011 | Accepted: visual direction "Calm Signal". Infineon branding not requested → no Infineon branding (orchestrator assumption, reversible). |
| DEC-012 | Accepted: plain MQTT 1883 on isolated demo network with compensating controls (threat-model ruling a). |
| DEC-013 | **No E84 kits available.** Possible remote access via Infineon Live Lab (https://www.infineon.com/design-resources/boards-and-kits/infineon-live-lab — lists "PSOC Edge E84 Evaluation", powered by TenXer Labs, live video feeds; slot availability uncertain). Hardware evidence target becomes **HW-REMOTE** (best effort); HW-PHYSICAL is not achievable; default demo evidence SIMULATED. |
## Resolved decisions (human, 2026-11-27, continued)
| ID | Decision |
|---|---|
| DEC-014 | Live Lab booking is a **human task** (HUMAN-T01). Planning does **not** rely on it; a slot may be unavailable. Orchestrator asks the human for status before the ITER-01 hardware go/no-go. |
| DEC-015 | Level A only (remote vendor radar example, HW-REMOTE capability evidence). Level B is out of the committed scope. |
| DEC-016 | Live Lab screenshots/video may be shown in the demo, labelled HW-REMOTE. |

## Human tasks
| ID | Task | Status |
|---|---|---|
| HUMAN-T01 | Try to book an Infineon Live Lab "PSOC Edge E84 Evaluation" session before end of ITER-01 and report availability. | NOT_STARTED |
| HUMAN-T02 | Approve raising the Podman machine memory from 2 GiB to 4 GiB. | DONE — approved 2026-11-28; not needed: WSL VM already has 7.5 GiB (Podman's "2GiB" is metadata; resize unsupported on WSL) |
| HUMAN-T03 | Create `.env.example` at repo root (agents blocked by content policy). | IN_PROGRESS — file created by human (untracked); commit pending |
| HUMAN-T04 | Authorize commit + push so `.github/workflows/ci.yml` runs once (US-001-AC4); check unverified action SHAs / gitleaks version on first run. | NOT_STARTED |
| HUMAN-T05 | Critical-mode sign-off of US-002 (sign-in, roles, sign-out) — demo steps in [delivery report](reports/ITER-00-delivery-report.md#demo-instructions). | NOT_STARTED |
## Architecture decisions (Proposed unless noted)
- [ADR-0001](../architecture/decisions/ADR-0001-adopt-copilot-multi-agent-ecosystem.md) (Accepted), [ADR-0002](../architecture/decisions/ADR-0002-podman-container-runtime.md) (Accepted)
- [ADR-0003](../architecture/decisions/ADR-0003-modular-monolith.md) modular monolith · [ADR-0004](../architecture/decisions/ADR-0004-sqlite-efcore-booking-integrity.md) SQLite + slot-claim uniqueness · [ADR-0005](../architecture/decisions/ADR-0005-realtime-signalr-rest-resync.md) SignalR + REST resync · [ADR-0006](../architecture/decisions/ADR-0006-mqtt-ingestion-mosquitto-mqttnet.md) Mosquitto + MQTTnet, per-device ACL · [ADR-0007](../architecture/decisions/ADR-0007-demo-authentication.md) demo auth + CSRF filter · [ADR-0008](../architecture/decisions/ADR-0008-frontend-toolchain.md) Angular + Node LTS pin · [ADR-0009](../architecture/decisions/ADR-0009-simulator-first-class-device-source.md) simulator as first-class device

## Remaining work
Close ITER-00 (human actions T03 commit, T04, T05) → ITER-01 (first booking workflow + carry-over items + HW spike go/no-go) → ITER-02 → (ITER-03 stretch) → hardening/demo.

## Next recommended action
(1) Human: commit `.env.example`, authorize commit/push so CI runs once (HUMAN-T04), sign off US-002 (HUMAN-T05). (2) Orchestrator: record CI run URL in the QA report, PO re-accepts US-001, close ITER-00. (3) Start ITER-01 via `iteration-planning` including the ITER-00 carry-over list (backlog "ITER-00 carry-over into ITER-01"). Subagent rules from RISK-004 apply (pre-create directories, bounded commands, narrow relaunch on stall, freeze tree during integration).

