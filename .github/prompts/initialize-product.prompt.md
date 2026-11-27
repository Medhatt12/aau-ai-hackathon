---
name: initialize-product
description: 'Coordinate product discovery, architecture, UX direction and initial backlog for the product.'
agent: orchestrator
argument-hint: '[optional focus or time box]'
---
Initialize product planning for this repository.

1. Load the `agent-orchestration` skill. Read `docs/delivery/CURRENT_STATE.md` and `docs/product/product-brief.md`.
2. Delegate to `product-owner` (skills `product-discovery`, `mvp-definition`, `backlog-management`, `user-story-writing`): vision, personas, success metrics, roadmap, prioritized backlog with epics/features/stories, MVP cut line, open product questions.
3. In parallel (different documentation areas), delegate to `architect` (skills `architecture-design`, `architecture-decision-records`, `integration-contracts`): initial architecture overview, module map, contract inventory, first ADRs, technical risks.
4. Delegate to `ux-designer` (skills `ui-ux-design`, `design-system`): visual direction, design tokens, primary journeys for the MVP.
5. Delegate to `security-engineer` (skill `threat-modeling`): initial threat model and privacy requirements.
6. Consolidate, resolve conflicts per the collaboration protocol, list open decisions for the human, and propose ITER-00 and ITER-01 using `iteration-planning`.
7. Update `docs/delivery/CURRENT_STATE.md`. Do not write application code.

Additional input: ${input:focus:optional focus or time box}

> Local-harness entry point. In the Copilot harness, select the `orchestrator` agent and use the equivalent skill slash command (see docs/agents/invocation-guide.md).
