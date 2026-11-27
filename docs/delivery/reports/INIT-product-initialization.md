# INIT — Product initialization report

| Field | Value |
|---|---|
| Date | 2026-11-27 |
| Mode / profile | standard / hackathon (documentation only; gates C–F NOT_APPLICABLE — no code) |
| Status | READY_FOR_REVIEW — **awaiting human approval** |

## Agents actually invoked (Copilot `task` tool subagents)
| Task | Agent | Attempts | Result |
|---|---|---|---|
| INIT-T01 | product-owner | 1 (+2 follow-ups) | READY_FOR_REVIEW |
| INIT-T02 | architect | 2 (attempt 1 stalled ~40 min, cancelled) + c1 | READY_FOR_REVIEW |
| INIT-T03 | ux-designer | 1 (+ write follow-up; could not create folders) | READY_FOR_REVIEW |
| INIT-T04 | embedded-engineer | 3 (attempts 1–2 hung on web fetches; attempt 3 offline) | READY_FOR_REVIEW (all capabilities UNVERIFIED) |
| INIT-T05 | edge-ai-engineer | 3 (same as T04) | READY_FOR_REVIEW (planning draft) |
| INIT-T06 | iot-engineer | 1 + c1 + c2 | READY_FOR_REVIEW |
| INIT-T07 | security-engineer | 1 | verdict CHANGES_REQUIRED → 2 MAJOR + 3 MINOR findings resolved in c1 by architect, iot-engineer, product-owner |

## Artifacts
| Area | Files | Owner |
|---|---|---|
| Product | [vision](../../product/vision.md), [personas](../../product/personas.md), [success-metrics](../../product/success-metrics.md), [business-rules](../../product/business-rules.md) (BR-001…032), [backlog](../../product/backlog.md) (EPIC-001…009, FEAT-001…013, US-001…031), [roadmap](../../product/roadmap.md), [mvp-scope](../../product/mvp-scope.md), [features/](../../product/features/) FEAT-001…004 | product-owner |
| Architecture | [overview](../../architecture/overview.md), [domain-model](../../architecture/domain-model.md), [guidelines](../../architecture/guidelines.md), [security-boundaries](../../architecture/security-boundaries.md), [contracts/](../../architecture/contracts/README.md), ADR-0003…0009 (Proposed) | architect (+ iot-engineer for `mqtt-*`) |
| UX | [docs/ux/](../../ux/README.md) — visual direction "Calm Signal", design system, journeys, interaction patterns, accessibility, 6 screen specs | ux-designer |
| Security | [threat-model](../../security/threat-model.md) (TM-01…23, TM-P1…P7), [security-requirements](../../security/security-requirements.md) (SEC-REQ-01…28) | security-engineer |
| Hardware | [capabilities](../../hardware/capabilities.md), [hardware-strategy](../../hardware/hardware-strategy.md), [build-and-flash](../../hardware/build-and-flash.md), [device-communication-and-simulation](../../hardware/device-communication-and-simulation.md), [models/](../../hardware/models/README.md) | embedded / iot / edge-ai |
| Delivery | [ITER-00](../iterations/ITER-00.md), [ITER-01](../iterations/ITER-01.md) (proposed) | orchestrator |

## Checks executed
| Command | Result |
|---|---|
| `node scripts/validate-agent-ecosystem.mjs` | PASSED, 0 warnings (174 Markdown files, links checked) |
| Local hardware tooling check (embedded-engineer) | No ModusToolbox, no `make`, no kit connected |
| JSON Schema validation of MQTT examples | NOT_RUN (no validator installed; ITER-00-T01) |
| Mermaid rendering | NOT_RUN |

## Cross-agent conflicts resolved
| Conflict | Resolution |
|---|---|
| Backend cannot verify MQTT publisher identity (SEC F-01) | Broker per-device ACL + automated ACL smoke test; backend checks topic/payload/registry (ADR-0006, mqtt-telemetry 1.0.1) |
| CSRF on body-less POSTs (SEC F-03) | Global JSON Content-Type + Origin filter incl. hub (ADR-0007, rest-api-v1) |
| Device timestamp vs receive time (ADR-0006 vs BR-011) | PO adopted receive time (BR-011 v2) |
| Penalty fairness (SEC ruling c) | BR-012 v2 / BR-020 v2: unverified windows, evidence snapshot, feature flag until appeal VERIFIED |
| People count | Dropped from MVP (BR-017 v2); contract example clean-up in INIT-T06-c2 |

## Estimation re-baseline (orchestrator)
Product-owner estimates are story-only. Orchestrator delivery estimates add scaffolding, review, QA, integration and correction-loop buffer.

| Iteration | Demo sentence | PO story h | Delivery h (est.) | Cumulative |
|---|---|---|---|---|
| ITER-00 Foundation | Stack starts healthy; Emma signs in; simulated heartbeat | 12 | 26 | 26 |
| ITER-01 Booking (+ HW spike in parallel) | Book a room; conflicts (also concurrent) rejected; cancel | 12 | 20 (+6 HW) | 52 |
| ITER-02 Intelligent occupancy | Unused booked room detected and auto-released live; check-in; early release; Unknown never free | 17 | 26 | 78 |
| ITER-03 Responsible & efficient usage | EcoPoints + appealable penalties; Eco mode; one room on real E84 radar (if go) | 23 | 22 (+10 HW) | 110 |
| ITER-04 Hardening & demo | Rehearsed reproducible demo, labelled simulator fallback | — | 8 | 118 |

Implication: with ~80 developer-hours, commit ITER-00 → ITER-02 + an 8 h hardening slot (≈ 86 h, i.e. slightly over → cut US-006-AC5 retention and US-013 if needed); ITER-03 is stretch. With ~120 h, the PO's full "80 h band" fits.
