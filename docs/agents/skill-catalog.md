# Skill Catalog

45 skills in [.github/skills/](../../.github/skills/). They are reusable and project-independent, and they load on demand. Authoring rules: [skill-authoring-standard.md](skill-authoring-standard.md).

## Consolidation decisions

The requested catalog listed 52 skills. Seven were merged into a closely related skill, because a separate skill would only repeat it:

| Requested | Merged into | Reason |
|---|---|---|
| `feature-prioritization` | `backlog-management` | Prioritization is a backlog operation with the same inputs and outputs |
| `acceptance-criteria` | `user-story-writing` | Writing AC can't be separated from writing the story. The template stays separate: [acceptance-criteria.md](../templates/acceptance-criteria.md) |
| `modular-monolith` | `architecture-design` (reference file `references/modular-monolith.md`) | A style choice within architecture design |
| `typescript-development` | `angular-development` + [angular-typescript instructions](../../.github/instructions/angular-typescript.instructions.md) | TypeScript is used only in the Angular frontend |
| `user-journey-design`, `responsive-design` | `ui-ux-design` | Steps of the same design procedure |
| `unit-testing`, `regression-testing` | `automated-testing` (regression also in `release-validation`) | Same test strategy procedure |

One skill was **added**: `defect-resolution`, which backs the `fix-defect` workflow.

## Catalog and skill-to-agent mapping

| Area | Skill | Primary agents | Also used by |
|---|---|---|---|
| Product | `product-discovery` | product-owner | orchestrator |
| Product | `backlog-management` | product-owner | orchestrator |
| Product | `user-story-writing` | product-owner | qa-engineer |
| Product | `mvp-definition` | product-owner | orchestrator |
| Product | `product-acceptance` | product-owner | orchestrator |
| Architecture | `architecture-design` | architect | code-reviewer |
| Architecture | `architecture-decision-records` | architect | all (proposals) |
| Architecture | `domain-modeling` | architect | dotnet-developer, database-engineer |
| Architecture | `api-design` | architect | dotnet-developer, angular-developer |
| Architecture | `event-driven-design` | architect | dotnet-developer, iot-engineer |
| Architecture | `integration-contracts` | architect, iot-engineer | integration-engineer, all developers |
| Development | `dotnet-development` | dotnet-developer | code-reviewer |
| Development | `angular-development` | angular-developer | code-reviewer |
| Development | `database-design` | database-engineer | architect |
| Development | `entity-framework` | database-engineer, dotnet-developer | |
| Development | `python-development` | python-developer | |
| Development | `real-time-communication` | dotnet-developer, angular-developer | architect |
| Hardware/IoT | `infineon-psoc-development` | embedded-engineer | edge-ai-engineer |
| Hardware/IoT | `embedded-cpp` | embedded-engineer | edge-ai-engineer, code-reviewer |
| Hardware/IoT | `embedded-ai` | edge-ai-engineer | embedded-engineer |
| Hardware/IoT | `sensor-integration` | embedded-engineer | edge-ai-engineer |
| Hardware/IoT | `mqtt-integration` | iot-engineer | dotnet-developer, python-developer, embedded-engineer |
| Hardware/IoT | `device-simulation` | python-developer | iot-engineer, qa-engineer |
| Hardware/IoT | `hardware-verification` | embedded-engineer | qa-engineer, integration-engineer, edge-ai-engineer |
| UI/UX | `ui-ux-design` | ux-designer | |
| UI/UX | `design-system` | ux-designer | angular-developer |
| UI/UX | `accessibility` | ux-designer | angular-developer, qa-engineer |
| UI/UX | `dashboard-design` | ux-designer | angular-developer |
| UI/UX | `ux-review` | ux-designer | |
| Quality/Security | `code-review` | code-reviewer | |
| Quality/Security | `automated-testing` | qa-engineer | all developers |
| Quality/Security | `integration-testing` | qa-engineer, integration-engineer | dotnet-developer, iot-engineer |
| Quality/Security | `end-to-end-testing` | qa-engineer | integration-engineer, angular-developer |
| Quality/Security | `security-review` | security-engineer | |
| Quality/Security | `threat-modeling` | security-engineer | architect |
| Quality/Security | `performance-review` | code-reviewer | database-engineer, dotnet-developer |
| Delivery | `container-deployment` | devops-engineer | integration-engineer |
| Delivery | `ci-cd` | devops-engineer | |
| Delivery | `dependency-management` | devops-engineer | all developers, security-engineer |
| Delivery | `feature-delivery` | orchestrator | |
| Delivery | `iteration-planning` | orchestrator | product-owner |
| Delivery | `agent-orchestration` | orchestrator | |
| Delivery | `release-validation` | integration-engineer | qa-engineer, devops-engineer |
| Delivery | `demo-preparation` | integration-engineer | python-developer, product-owner |
| Delivery | `defect-resolution` | orchestrator | all developers, qa-engineer |
