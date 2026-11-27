---
name: prepare-demo
description: 'Prepare a reproducible end-to-end demonstration of the current accepted increment.'
agent: orchestrator
argument-hint: '[ITER-##]'
---
Prepare the demo of the current accepted increment.

Load `agent-orchestration` and `demo-preparation`. Delegate to `integration-engineer` (demo script, reset procedure, pre-flight checklist), `python-developer` (deterministic simulator scenarios) and `product-owner` (talking points tied to business value). Demonstrate only `ACCEPTED` functionality; label simulated parts honestly. Output `docs/delivery/reports/DEMO-ITER-##.md`.

Iteration: ${input:iteration:ITER-##}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
