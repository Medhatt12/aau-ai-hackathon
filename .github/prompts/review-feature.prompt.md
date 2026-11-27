---
name: review-feature
description: 'Run independent code, security, architecture and UX reviews of current changes.'
agent: orchestrator
argument-hint: '[FEAT-### and/or base ref]'
---
Run an independent review of the current changes.

Load `agent-orchestration`. Determine the diff scope (`git diff` against the given base) and the related AC. Delegate in parallel (read-only reviewers): `code-reviewer` (always), `security-engineer` when security-sensitive areas are touched, `ux-designer` (`ux-review`) for user-facing changes, `architect` for an architecture compliance check when boundaries or contracts changed. Consolidate findings with IDs and verdicts; do not fix anything. File reports under `docs/delivery/reports/`.

Scope: ${input:scope:FEAT-### and/or base ref}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
