---
name: plan-iteration
description: 'Select the next highest-value, demonstrable increment with the Product Owner.'
agent: orchestrator
argument-hint: '[ITER-## or time box]'
---
Plan the next iteration.

Load `agent-orchestration` and `iteration-planning`. Reconcile `docs/delivery/CURRENT_STATE.md` with the repository, delegate prioritization to `product-owner`, slice candidates vertically, check readiness, fit capacity with buffer, define gates, regression scope, risks and demo goal, and write `docs/delivery/iterations/ITER-##.md`. Ask the human to confirm significant scope changes.

Input: ${input:iteration:ITER-## or time box}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
