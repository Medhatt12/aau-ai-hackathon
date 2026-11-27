---
name: implement-story
description: 'Deliver a single user story with proportional governance.'
agent: orchestrator
argument-hint: '[US-### or story description]'
---
Deliver one user story.

Load `agent-orchestration` and `feature-delivery`. Usually lightweight or standard mode: confirm AC with `product-owner` if missing, check architecture conformance, delegate implementation to the minimal set of developers, then independent review, targeted QA and integration smoke as the mode requires. Do not invoke agents whose areas are untouched.

Story: ${input:story:US-### or description}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
