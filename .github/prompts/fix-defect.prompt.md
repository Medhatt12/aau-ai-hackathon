---
name: fix-defect
description: 'Coordinate defect investigation, correction, independent review and regression verification.'
agent: orchestrator
argument-hint: '[DEF-### or defect description]'
---
Resolve a defect.

Load `agent-orchestration` and `defect-resolution`. Register or read `DEF-###`, have the owning specialist reproduce it with a failing automated test where feasible, triage priority with `product-owner` (and `security-engineer` for security defects), fix by the owning specialist, independent `code-reviewer` review, `qa-engineer` regression verification, and `integration-engineer` check if cross-component. Close only with evidence.

Defect: ${input:defect:DEF-### or description}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
