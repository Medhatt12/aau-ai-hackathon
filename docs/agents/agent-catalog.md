# Agent Catalog

16 custom agents in [.github/agents/](../../.github/agents/). All inherit the model selected in the chat (no `model` pinned). Tool aliases are the verified Copilot aliases (`read`, `search`, `edit`, `execute`, `agent`, `web`, `todo`).

| Agent | Role | Tools | Writes | Invoked by |
|---|---|---|---|---|
| `orchestrator` | Engineering Delivery Lead, multi-agent coordinator, **primary entry point** | read, search, edit, execute, **agent**, todo | `docs/delivery/**`, minor coordination edits | human only (`disable-model-invocation: true`) |
| `product-owner` | Senior Technical Product Owner | read, search, edit | `docs/product/**` | orchestrator / human |
| `architect` | Principal Software Architect | read, search, edit, web | `docs/architecture/**` | orchestrator / human |
| `ux-designer` | Senior Product Designer & UX Architect | read, search, edit, web | `docs/ux/**` | orchestrator / human |
| `dotnet-developer` | Principal .NET/C# Engineer | read, search, edit, execute, web, todo | backend code + tests | orchestrator / human |
| `angular-developer` | Principal Angular/TypeScript Engineer | read, search, edit, execute, web, todo | frontend code + tests | orchestrator / human |
| `database-engineer` | Senior Database Architect | read, search, edit, execute, web | schema, EF config, migrations, seed data | orchestrator / human |
| `embedded-engineer` | Principal Embedded Systems Engineer (PSoC Edge E84) | read, search, edit, execute, web, todo | firmware, `docs/hardware/**` | orchestrator / human |
| `edge-ai-engineer` | Embedded AI / ML Specialist | read, search, edit, execute, web | model docs, inference code | orchestrator / human |
| `iot-engineer` | Senior IoT / Device Communication Engineer | read, search, edit, execute, web, todo | MQTT contract detail, ingestion/command adapters, broker config | orchestrator / human |
| `python-developer` | Senior Python Engineer (simulator, tooling) | read, search, edit, execute, web, todo | simulator, tooling, tests | orchestrator / human |
| `devops-engineer` | Principal DevOps & Platform Engineer | read, search, edit, execute, web, todo | Containerfiles, compose, workflows, env docs | orchestrator / human |
| `security-engineer` | Application Security Architect (independent reviewer) | read, search, edit, execute, web | `docs/security/**` only — never code | orchestrator / human |
| `qa-engineer` | Principal Quality Engineer | read, search, edit, execute, web, todo | test code, `docs/quality/**` — never production code | orchestrator / human |
| `code-reviewer` | Independent Code Reviewer | read, search, execute | nothing (read-only) | orchestrator / human |
| `integration-engineer` | Systems Integration & Release Engineer | read, search, edit, execute, todo | `docs/integration/**`, integration scripts | orchestrator / human |

## Design rules
- **Single delegator.** Only the orchestrator has the `agent` tool. It cannot itself be invoked as a subagent, so delegation depth is at most one and circular delegation is impossible (validated by `scripts/validate-agent-ecosystem.mjs`).
- **Least privilege.** Planning/design agents have no `execute`; the code-reviewer has no `edit`; security-engineer and qa-engineer must not touch production code (instruction-enforced, visible in tool logs).
- **All agents are user-invocable**, so the human can run the sequential fallback by selecting agents manually.
- Shared engineering rules live in [copilot-instructions.md](../../.github/copilot-instructions.md); agent files contain only role-specific guidance.
