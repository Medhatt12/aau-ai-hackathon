# Current Delivery State

```yaml
current_iteration: null
active_feature: null
delivery_mode: standard
profile: hackathon
delegation_mode: subagents
status: READY_FOR_REVIEW
last_updated: 2026-11-27
next_action: "Human: approve product/architecture/UX/backlog and answer DEC-001..DEC-013; then start ITER-00."
```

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
| ITER-00 Executable foundation | [ITER-00.md](iterations/ITER-00.md) | NOT_STARTED (awaiting approval) |
| ITER-01 First booking workflow + HW spike | [ITER-01.md](iterations/ITER-01.md) | NOT_STARTED |

## Completed tasks
| Task | Evidence |
|---|---|
| Multi-agent engineering ecosystem established | [ADR-0001](../architecture/decisions/ADR-0001-adopt-copilot-multi-agent-ecosystem.md) |
| Product initialization artifacts produced by specialists | [INIT report](reports/INIT-product-initialization.md); `node scripts/validate-agent-ecosystem.mjs` PASSED (174 files, 0 warnings) |

## Agent assignments
None active (INIT-T06-c2 contract clean-up may still be finishing).

## Open review findings
None open. SEC F-01..F-05 resolved in INIT c1 (see INIT report).

## Test evidence
No application code. MQTT schema validation NOT_RUN (ITER-00-T01).

## Open issues and risks
| ID | Description | Owner |
|---|---|---|
| RISK-001 | `podman compose up --wait` unreliable (poll health); Podman machine 2 GiB — raise to 4 GiB; Testcontainers+Podman unverified. | devops-engineer / human |
| RISK-002 | Node.js 23 non-LTS; mitigation ADR-0008 (pin LTS). | devops-engineer |
| RISK-003 | E84: no toolchain installed, no kit detected; all capabilities UNVERIFIED. Go/no-go at end of ITER-01. | embedded-engineer / human |
| RISK-004 | Orchestrator-started delegation verified this session (`task` tool). Subagent web fetches can hang. | orchestrator |
| RISK-005 | Estimate gap: PO story estimates exclude scaffolding/review/QA/integration; delivery estimate ≈ 1.5× (80 h band ≈ 118 h). | orchestrator / product-owner |
| RISK-006 | SQLite write contention under concurrent bookings + telemetry (ADR-0004 mitigations; concurrency test gate). | dotnet-developer |
| RISK-007 | Plain MQTT on demo LAN (TM-09) — accepted for demo only with compensating controls (threat-model ruling a). | security-engineer / human |

## Open decisions (human)
| ID | Question / proposal | Owner |
|---|---|---|
| DEC-001 | Time box and team capacity (developer-hours). Planning assumes ~80 h. | human |
| DEC-002 | Simulated-only MVP acceptable if hardware go/no-go fails (labelled SIMULATED). Proposed: yes. | human / product-owner |
| DEC-003 | Single organization for MVP (OrganizationId seam kept). Proposed: yes (ADR-0007). | human |
| DEC-004 | Seeded demo users, env-configured passwords, cookie auth. Proposed: yes (ADR-0007). | human |
| DEC-006 | Unknown occupancy at grace end → no auto-release, booking "Unconfirmed". Proposed: yes. | human |
| DEC-007 | Unknown occupancy → Comfort mode. Proposed: yes. | human |
| DEC-008 | Demo-configurable timers shown in UI. Proposed: yes. | human |
| DEC-009 | Penalties only with appeal, behind feature flag (BR-020 v2). Proposed: yes. | human |
| DEC-010 | Accept ADR-0003…0009 (Proposed). | human / architect |
| DEC-011 | Accept visual direction "Calm Signal"; Infineon branding? (UXQ-07) | human / ux-designer |
| DEC-012 | Accept plain MQTT 1883 on isolated demo network with compensating controls (threat-model ruling a). | human / security-engineer |
| DEC-013 | Hardware logistics: number of kits + revision, who installs ModusToolbox (admin rights), isolated demo Wi-Fi. | human |

DEC-005 (assume 80 h band) is merged into DEC-001.

## Architecture decisions (Proposed unless noted)
- [ADR-0001](../architecture/decisions/ADR-0001-adopt-copilot-multi-agent-ecosystem.md) (Accepted), [ADR-0002](../architecture/decisions/ADR-0002-podman-container-runtime.md) (Accepted)
- [ADR-0003](../architecture/decisions/ADR-0003-modular-monolith.md) modular monolith · [ADR-0004](../architecture/decisions/ADR-0004-sqlite-efcore-booking-integrity.md) SQLite + slot-claim uniqueness · [ADR-0005](../architecture/decisions/ADR-0005-realtime-signalr-rest-resync.md) SignalR + REST resync · [ADR-0006](../architecture/decisions/ADR-0006-mqtt-ingestion-mosquitto-mqttnet.md) Mosquitto + MQTTnet, per-device ACL · [ADR-0007](../architecture/decisions/ADR-0007-demo-authentication.md) demo auth + CSRF filter · [ADR-0008](../architecture/decisions/ADR-0008-frontend-toolchain.md) Angular + Node LTS pin · [ADR-0009](../architecture/decisions/ADR-0009-simulator-first-class-device-source.md) simulator as first-class device

## Remaining work
Human approval → ITER-00 → ITER-01 (+ HW spike, go/no-go) → ITER-02 → (ITER-03 stretch at 80 h) → hardening/demo.

## Next recommended action
Human reviews the INIT report, answers DEC-001…DEC-013, and approves ITER-00. Orchestrator then dispatches ITER-00-T01 (iot-engineer) followed by T02–T04 in parallel.
