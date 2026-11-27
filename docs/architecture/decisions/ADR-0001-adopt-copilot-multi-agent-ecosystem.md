# ADR-0001: Adopt a Copilot-harness multi-agent engineering ecosystem

| Field | Value |
|---|---|
| Status | Accepted |
| Date | 2026-11-27 |
| Deciders | human project owner (requested), established during ecosystem initialization |
| Related | [invocation-guide.md](../../agents/invocation-guide.md), [enforcement.md](../../engineering/enforcement.md) |

## Context
The team uses GitHub Copilot in VS Code (Claude Opus selected as model) and wants a reusable, governed multi-agent organization covering the full SDLC. VS Code currently offers several agent harnesses. Official documentation (verified 2026-11-27) states:
- The **Local** harness is deprecated and will be removed by February 2027; `.prompt.md` files, `handoffs` and the `agents` allow-list are Local-only.
- The **Copilot** harness supports `.github/agents/*.agent.md`, `.github/skills/*/SKILL.md`, `.github/copilot-instructions.md`, `.github/instructions/*.instructions.md`, repository hooks in `.github/hooks/*.json`, and subagent delegation through its native `task` tool (tool alias `agent`).
- The underlying model choice does not imply the Claude Code harness.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Copilot-harness native files (chosen) | Supported going forward; shared by VS Code, Copilot CLI and app; real subagent delegation; skills load on demand | No handoff buttons; no per-agent subagent allow-list |
| B. Local-harness design with handoffs and prompt files | Handoff buttons; prompt file slash commands | Deprecated harness; removal planned |
| C. Claude-format agents in `.claude/agents` | Native for the Claude harness | Not the chosen harness; would diverge from Copilot tooling |

## Decision
Option A. Agent files use only fields shared by both VS Code harnesses (`name`, `description`, `tools`, `user-invocable`, `disable-model-invocation`) so they remain loadable; no `model` is set (agents inherit the selected model). Workflows are implemented as skills (Copilot slash commands). `.prompt.md` entry points are also provided because they were requested; they are thin wrappers over the skills and work only in the Local harness.

Recursion control: only the orchestrator has the `agent` tool; the orchestrator has `disable-model-invocation: true`, so it cannot be invoked as a subagent — delegation depth is at most one and cycles are impossible.

## Consequences
- Positive: forward-compatible configuration; least-privilege tools; deterministic validator and CI check; destructive-command hook.
- Negative: no UI handoff buttons; sequential manual fallback is documented instead. Prompt files will stop working when the Local harness is removed.
- Follow-up: runtime smoke test of custom-agent delegation in a fresh Copilot session (RISK-004).

## Verification
`node scripts/validate-agent-ecosystem.mjs` (CI: `.github/workflows/agent-ecosystem.yml`).
