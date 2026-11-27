# aau-ai-hackathon

**SpacePulse**: an intelligent space management platform for the Infineon hackathon.

This repository is organized as a multi-agent software engineering organization for GitHub Copilot (Copilot harness):

- Agents: [.github/agents/](.github/agents/). The entry point is **orchestrator**.
- Skills (workflows and procedures): [.github/skills/](.github/skills/)
- Repository rules: [.github/copilot-instructions.md](.github/copilot-instructions.md) and [.github/instructions/](.github/instructions/)
- Governance, templates and delivery state: [docs/](docs/README.md)

Start with the [invocation guide](docs/agents/invocation-guide.md).

Validate configuration changes with:

```
node scripts/validate-agent-ecosystem.mjs
```
