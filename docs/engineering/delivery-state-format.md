# Delivery State Format

The delivery state lets any new session (human or agent) continue work without chat history. The **orchestrator** is the only writer of `docs/delivery/**`.

## Files

| File | Purpose |
|---|---|
| `docs/delivery/CURRENT_STATE.md` | Single source of truth for "where are we now". Short; overwritten section by section. |
| `docs/delivery/iterations/ITER-##.md` | Plan and progress for one iteration ([template](../templates/iteration-plan.md)). |
| `docs/delivery/reports/<ID>.md` | Immutable reports: `REV-*`, `SEC-*`, `UXR-*`, `QA-*`, `INT-*`, `DR-*`, `DEMO-*`. Evidence artifacts under `reports/evidence/<ID>/`. |

## CURRENT_STATE.md structure

1. A fenced `yaml` block named **state** (machine-readable, validated by the ecosystem validator):

```yaml
current_iteration: ITER-00        # or null
active_feature: null              # FEAT-### or null
delivery_mode: standard           # lightweight | standard | critical
profile: hackathon                # hackathon | production-hardening
delegation_mode: subagents        # subagents | manual-sequential
status: IN_PROGRESS               # protocol status vocabulary
last_updated: 2026-11-27
next_action: "short imperative sentence"
```

2. Markdown sections (keep each short; link to details):
   - Product objectives and approved scope (links to backlog)
   - Agent assignments (task, agent, status)
   - Dependencies
   - Completed tasks (with evidence links)
   - Review findings open (IDs, severity, owner)
   - Test evidence (latest results per suite)
   - Open issues / defects / risks
   - Open decisions (`DEC-###`, owner) and resolved decisions
   - Architecture decisions (ADR links)
   - Remaining work
   - Next recommended action

## Rules
- Store concise decisions, evidence and outcomes — no chat transcripts or private reasoning.
- Use only protocol status values; the validator rejects others in the `state` block.
- Update at every phase transition, not only at the end.
- Before writing, re-read the file (another session may have updated it) and reconcile.
