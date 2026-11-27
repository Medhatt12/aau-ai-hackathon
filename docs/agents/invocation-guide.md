# Agent Invocation Guide

## Verified capabilities

Verified against official documentation on 2026-11-27 (VS Code "Custom agents", "Custom agent file reference", "Use subagents", "Agent Skills", "Prompt files", "Custom instructions reference", "Hooks"; GitHub "Custom agents configuration" and "Hooks reference").

| Capability | Status in this repo | Notes |
|---|---|---|
| Harness | **Copilot harness** (target) | The Local harness is deprecated (removal by Feb 2027). |
| Custom agents `.github/agents/*.agent.md` | Used | Fields used: `name`, `description`, `tools`, `disable-model-invocation`. No `model` (agents inherit the selected model, e.g. Claude Opus). |
| Tool aliases | `read`, `search`, `edit`, `execute`, `agent`, `web`, `todo` | Copilot aliases; unknown names are ignored by the runtime, rejected by our validator. |
| Subagent delegation | Copilot native `task` tool via the `agent` alias | Orchestrator only. |
| `agents` allow-list, `handoffs` | **Not used** | Local-only per docs; Copilot doesn't accept them. |
| Agent `skills` frontmatter | Not used (deliberately) | It preloads skill content; we rely on on-demand skill loading to save context. |
| Skills `.github/skills/<name>/SKILL.md` | Used (45) | Slash commands + automatic loading by description. |
| Instructions | `.github/copilot-instructions.md` + `.github/instructions/*.instructions.md` with `applyTo` | |
| Prompt files `.github/prompts/*.prompt.md` | Provided (9) | **Run only in the Local harness.** Copilot equivalents are listed below. |
| Hooks `.github/hooks/*.json` | `preToolUse` guard for destructive shell commands | Requires a trusted workspace and hooks enabled. |
| Nested subagents | Not used | Specialists have no `agent` tool. |

Unverified at runtime in this repository: actual custom-agent delegation in a fresh session, hook `matcher` support in the VS Code Copilot harness (the script filters tools itself, so it's safe either way), and the `ask` decision UX in VS Code.

## Selecting the orchestrator

1. Open the repository in VS Code. In the Chat view, set **Session Target** to **Copilot**.
2. Open the **Agent** dropdown and pick **orchestrator**. If it isn't listed, run **Chat: Open Customizations** → **Agents** and check for file errors.
3. Keep the model you prefer (for example Claude Opus). Agents don't override it.
4. Describe the objective, or use one of the workflows below.

## Workflow entry points

| Workflow | Copilot harness (recommended) | Local harness (deprecated) |
|---|---|---|
| Initialize product | orchestrator + "Initialize SpacePulse product planning: product discovery, architecture, UX direction, threat model, initial backlog. No application code." | `/initialize-product` |
| Plan iteration | orchestrator + `/iteration-planning <time box>` | `/plan-iteration` |
| Implement feature | orchestrator + `/feature-delivery FEAT-###` | `/implement-feature` |
| Implement story | orchestrator + `/feature-delivery US-###` (lightweight/standard mode) | `/implement-story` |
| Review feature | orchestrator + "Review the current changes for FEAT-### (code, security, UX, architecture as applicable)" | `/review-feature` |
| Validate release | orchestrator + `/release-validation ITER-##` | `/validate-release` |
| Prepare demo | orchestrator + `/demo-preparation ITER-##` | `/prepare-demo` |
| Resume delivery | orchestrator + `/agent-orchestration resume` | `/resume-delivery` |
| Fix defect | orchestrator + `/defect-resolution DEF-### or description` | `/fix-defect` |

Direct specialist use is fine for small, scoped tasks (for example select `code-reviewer` and ask it to review a diff). Record outcomes in the delivery state if they belong to tracked work.

## Smoke test (run once in a fresh session)

Run this to confirm that delegation actually happens:

1. Start a **new** Copilot session with the **orchestrator** selected.
2. Send:
   > Smoke test, no implementation and no file edits: delegate an assessment of a hypothetical "room booking" feature to the product-owner, architect and ux-designer subagents in parallel. Each returns at most 15 lines: product-owner gives 3 stories with AC; architect gives affected modules and contracts; ux-designer gives the key screens and states. Consolidate their actual outputs and list the agents you actually invoked.
3. Check the chat for three subagent invocations (subagent indicators / **Open Subagent**). Each subagent's tool activity should be read-only.
4. Confirm that no files changed (`git status`).

If no subagent indicators appear, the orchestrator didn't delegate. Use the sequential fallback below and record `delegation_mode: manual-sequential` in `CURRENT_STATE.md`.

## Sequential fallback

Use this when subagent delegation is unavailable (other harness, policy, or tool missing):

1. The orchestrator writes the [work assignment](../templates/work-assignment.md) for the next specialist and stops. It must not write the specialist's answer itself.
2. The human selects that specialist agent in a new chat and pastes the assignment.
3. The specialist returns a [completion report](../templates/completion-report.md).
4. The human selects the orchestrator again and pastes the report (or points to the filed report). The orchestrator consolidates, updates the state, and prepares the next assignment.

The phase order, gates and the 3-cycle limit stay the same.
