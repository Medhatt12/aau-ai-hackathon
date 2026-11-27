# Delivery Modes and Profiles

The orchestrator selects one **mode** per piece of work and one **profile** per iteration, and records the rationale in [CURRENT_STATE.md](../delivery/CURRENT_STATE.md).

## Modes (proportional governance)

### Lightweight
For minor bugs, small UI adjustments, documentation corrections, low-risk maintenance.
- Agents: one relevant specialist + `code-reviewer` (+ `ux-designer` review for visible UI changes).
- Readiness: short objective + AC inside the work assignment.
- Verification: targeted tests; QA and integration only if behavior or cross-component wiring changes.

### Standard feature
For new product functionality, cross-component changes, moderate architectural complexity.
- Agents: `product-owner`, `architect` (when needed), `ux-designer` (when user-facing), relevant developers, `code-reviewer`, `qa-engineer`, `integration-engineer`, orchestrator.
- Full [feature-delivery](../../.github/skills/feature-delivery/SKILL.md) workflow.

### Critical change
For authentication/authorization, tenant isolation, database integrity, hardware safety, major architectural changes, security-sensitive integrations, destructive data migrations.
- Mandatory: architecture review + ADR, threat model update, `security-engineer` review, integration verification, human approval before merge/apply.

Escalate a lightweight item to standard/critical as soon as it touches one of the critical areas.

## Profiles

### Hackathon fast-delivery profile (current)
- Prioritize working end-to-end scenarios; fewer features, each integrated and demonstrable.
- Simple architecture; reuse established patterns; concise documentation (tables over prose).
- Run fast relevant tests continuously; full regression at each integration checkpoint.
- Parallelize independent work; avoid unnecessary agent invocations.
- Defer nonessential scope explicitly; keep the simulator available as fallback.
- **Not relaxed:** security and privacy rules, honesty about simulated functionality, independent review, correctness, integration.

### Production-hardening profile (post-hackathon)
- All of the above plus: SHA-pinned actions and digest-pinned images; full threat model; performance budgets enforced; ADRs for all significant decisions; coverage of negative/abuse cases; observability (structured logs, metrics, traces); backup/restore and migration rollback procedures; dependency update automation.
