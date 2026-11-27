---
name: validate-release
description: 'Run QA and integration validation for the current increment or release.'
agent: orchestrator
argument-hint: '[ITER-## or FEAT-###]'
---
Validate release readiness.

Load `agent-orchestration` and `release-validation`. Delegate functional verification to `qa-engineer` and integration validation to `integration-engineer` (clean build, startup, migrations, contracts, real-time paths, E2E, regression of accepted workflows, evidence class for hardware). Report verdicts with evidence; route failures to owners. Never report unexecuted checks as passed.

Target: ${input:target:ITER-## or FEAT-###}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
