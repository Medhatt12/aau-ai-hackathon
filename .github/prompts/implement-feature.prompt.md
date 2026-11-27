---
name: implement-feature
description: 'Deliver a feature end to end through the full lifecycle and quality gates A-G.'
agent: orchestrator
argument-hint: '[FEAT-### or feature description]'
---
Deliver the feature through the complete lifecycle.

Load `agent-orchestration` and `feature-delivery`. Select the delivery mode with rationale, then run all phases: product readiness, architecture readiness, UX readiness, implementation planning, implementation by specialist subagents, independent review (code, plus security/UX when applicable) with at most 3 correction cycles per gate, QA, integration validation, product acceptance and closure. Record actual evidence only; update delivery state at every phase.

Feature: ${input:feature:FEAT-### or description}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
