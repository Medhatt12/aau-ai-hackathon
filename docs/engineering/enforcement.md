# Enforcement: AI Guidance vs Deterministic Checks

Agent instructions guide behavior but do not guarantee it. "An agent says the code is correct" never replaces executable verification. This table records which rules are enforced deterministically and which rely on agent discipline plus independent review.

## Active now (ecosystem initialization)

| Rule | Mechanism | Where |
|---|---|---|
| Agent/skill/instruction/prompt files are well-formed; names unique; skill names match folders; tool aliases known; references resolve; status vocabulary valid | Node script, no dependencies | [scripts/validate-agent-ecosystem.mjs](../../scripts/validate-agent-ecosystem.mjs) |
| Same validation on every push/PR touching customization or docs | GitHub Actions | [.github/workflows/agent-ecosystem.yml](../../.github/workflows/agent-ecosystem.yml) |
| No force-push; confirmation before `git reset --hard`, `git clean -f…`, branch deletion, database drop, container volume/system prune (Podman and Docker), recursive deletes outside temp | Copilot `preToolUse` hook (repository level) | [.github/hooks/](../../.github/hooks/) |
| Only the orchestrator can delegate; nobody can invoke the orchestrator as a subagent | Tool allow-lists (`agent` only on orchestrator) and `disable-model-invocation: true` on orchestrator | [.github/agents/](../../.github/agents/) |
| Reviewer cannot use edit tools | Tool allow-list (`read`, `search`, `execute`) | [code-reviewer.agent.md](../../.github/agents/code-reviewer.agent.md) |

Limitations:
- The `execute` tool can modify files through shell commands; reviewer read-only behavior for shell use is instruction-enforced and visible in tool logs.
- Repository hooks run only in trusted workspaces and when hooks are enabled (`chat.useHooks`); the hook is a safety net, not a permission system. Hook timeouts fail open (documented Copilot behavior).
- File-ownership boundaries for documentation (e.g. product-owner writes only `docs/product/`) are instruction-enforced and checked in review.

## Planned for Iteration 0 (devops-engineer)

| Gate | Check |
|---|---|
| C | `dotnet build` with warnings as errors; `dotnet test`; `dotnet format --verify-no-changes` |
| C | Angular `ng lint` (if configured), `ng test --watch=false`, `ng build` with budgets |
| C | Python `ruff check`, `ruff format --check`, type check, `pytest` |
| C | Vulnerability scans: `dotnet list package --vulnerable --include-transitive`, `npm audit`, `pip-audit` |
| B/C | Contract validation: JSON Schemas valid; fixture messages validate; OpenAPI diff for breaking changes |
| B | Architecture tests for module boundaries |
| F | `podman compose up -d` + health polling smoke test + E2E smoke |
| — | Branch protection with required status checks (human configures on GitHub) |
