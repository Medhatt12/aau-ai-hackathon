---
name: resume-delivery
description: 'Recover the persisted delivery state and continue incomplete work without duplication.'
agent: orchestrator
---
Resume delivery.

Load `agent-orchestration` and follow section "A. Start or resume": read `docs/delivery/CURRENT_STATE.md`, the active iteration file and latest reports; compare with `git status`/`git log`; re-verify claimed statuses with cheap checks; record the reconciled state; then continue from the earliest incomplete phase using the matching workflow skill. Do not redo completed and verified work. Never overwrite uncommitted changes you did not make.

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
