# aau-ai-hackathon

**SpacePulse**: an intelligent space management platform for the Infineon hackathon.

This repository is organized as a multi-agent software engineering organization for GitHub Copilot (Copilot harness):

- Agents: [.github/agents/](.github/agents/). The entry point is **orchestrator**.
- Skills (workflows and procedures): [.github/skills/](.github/skills/)
- Repository rules: [.github/copilot-instructions.md](.github/copilot-instructions.md) and [.github/instructions/](.github/instructions/)
- Governance, templates and delivery state: [docs/](docs/README.md)

Start with the [invocation guide](docs/agents/invocation-guide.md).

## Getting started

Prerequisites: Podman 5.x (machine running), PowerShell 7, and podman-compose 1.6+ (`pip install podman-compose`;
the scripts find it on `PATH` or in the Python Scripts folders, otherwise set `SPACEPULSE_COMPOSE` to its full path).

```powershell
pwsh deploy/scripts/new-env.ps1   # once: creates the git-ignored .env (variables of .env.example, random passwords)
pwsh deploy/scripts/start.ps1     # build, start, wait until healthy -> http://localhost:8080
pwsh deploy/scripts/stop.ps1      # stop (data volumes are kept)
```

`.env.example` documents the variables; do not copy it by hand — `new-env.ps1` generates `.env` from it.

**Sign in** at <http://localhost:8080> with a demo account:

| Email | Role |
|---|---|
| `emma@spacepulse.local` | Employee |
| `ben@spacepulse.local` | Employee |
| `felix@spacepulse.local` | Facility manager |

The passwords are the `SPACEPULSE_DEMO_PASSWORD_EMMA` / `_BEN` / `_FELIX` values in **your local `.env`** (look them
up there yourself). Never share them in chat, issues, screenshots or logs.

Do not run `deploy/scripts/acl-smoke.*` during a demo or QA session: it stops backend and simulator for ~15 s.

Details, troubleshooting and the smoke tests: [deploy/README.md](deploy/README.md).

Validate configuration changes with:

```
node scripts/validate-agent-ecosystem.mjs
```
