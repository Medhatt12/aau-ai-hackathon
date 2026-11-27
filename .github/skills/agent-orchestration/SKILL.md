---
name: agent-orchestration
description: Procedures for coordinating specialist subagents - selecting the minimal agent set and delivery mode, writing self-contained work assignments, running independent tasks in parallel safely, consolidating completion reports, maintaining and recovering the persisted delivery state (CURRENT_STATE.md), and the sequential fallback when subagent invocation is unavailable. Use when the orchestrator starts, delegates, consolidates, or resumes any delivery work.
argument-hint: "[objective, or 'resume']"
---

# Agent orchestration

## Purpose

Coordinate many specialists across many sessions without losing state, duplicating work, creating file conflicts, or fabricating results. Chat context is ephemeral; the repository is the source of truth.

## When to use

- At the start of any orchestrated task (always loaded by the `orchestrator`).
- When resuming interrupted delivery ("resume delivery").
- When consolidating results from several agents.
- Do not use for: the content of a phase (use the phase skill such as `feature-delivery`, `defect-resolution`).

## Prerequisites

- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) (IDs, statuses, formats).
- [CURRENT_STATE.md](../../../docs/delivery/CURRENT_STATE.md) and the active `docs/delivery/iterations/ITER-##.md`.
- `git status` output, to know about uncommitted user changes before assigning work.

## Procedure

### A. Start or resume

1. Read `CURRENT_STATE.md`, the active iteration file and the latest delivery report.
2. Run `git status` and `git log --oneline -10`. Compare with the state file: work recorded as done must exist in the repo; files changed but unrecorded must be investigated (they may be user changes — never overwrite them).
3. Reconcile: for each task marked `IN_PROGRESS` or `READY_FOR_REVIEW`, verify evidence (files, reports, tests). Re-run cheap verification (build/tests) rather than trusting the old status.
4. Record the reconciled state, then select the next action: the earliest incomplete phase of the active feature, or `iteration-planning` if nothing is active.

### B. Select mode and agents

1. Classify: lightweight, standard, critical ([delivery-modes.md](../../../docs/engineering/delivery-modes.md)). Record rationale in the state file.
2. List required agents per phase. Include only agents whose ownership area is touched. Typical minimal sets:
   - Backend bug: `dotnet-developer` → `code-reviewer` (→ `qa-engineer` if behavior-visible).
   - UI tweak: `angular-developer` → `code-reviewer` + `ux-designer` review.
   - New device telemetry: `architect` + `iot-engineer` (contract) → `embedded-engineer` / `python-developer` / `dotnet-developer` → reviewers → `qa-engineer` → `integration-engineer`.

### C. Write the work assignment

Use [work-assignment.md](../../../docs/templates/work-assignment.md). Make it self-contained:
- Link files instead of pasting them; paste only the AC and contract excerpts needed.
- Explicit file allow-list and deny-list.
- Exact verification commands.
- "Do not commit, push or delegate further. Return a completion report."

### D. Dispatch

1. Invoke the specialist as a subagent by its exact agent name through the agent/task tool.
2. Parallel dispatch only if: allow-lists do not overlap, no task consumes another's output, shared contracts already exist. Read-only reviewers may always run in parallel.
3. Never dispatch two writers to the same file, the same migration folder, or the same lockfile concurrently.
4. Use isolated worktrees/sessions for concurrent writers only when supported and authorized by the human; otherwise run writers sequentially.
5. No specialist delegates further. If a specialist needs another expert, it reports `BLOCKED` with the question and the orchestrator routes it.

### E. Consolidate

1. Validate every completion report: status uses protocol vocabulary; tests list actual commands and results; changed files exist (`git diff --stat`).
2. Spot-check claims cheaply (re-run the key test command). If a claim is unsupported, record it as `NOT_RUN`/unverified — never upgrade it.
3. File reports under `docs/delivery/reports/`; update task statuses, findings, decisions, risks and next action in the state file.

### F. Sequential fallback

If subagent invocation is unavailable (tool missing, harness without delegation, or policy), do not role-play specialists. Produce for the human: the agent to select, the ready-to-paste work assignment, and the expected report. Record `Delegation mode: manual sequential` in the state file. See [invocation-guide.md](../../../docs/agents/invocation-guide.md#sequential-fallback).

## Engineering checklist

- [ ] State file reconciled with the repository before new work starts.
- [ ] Mode and minimal agent set recorded with rationale.
- [ ] Every assignment self-contained with allow-list and verification commands.
- [ ] No overlapping writers in parallel.
- [ ] Every status change backed by a report or command output.
- [ ] Agents actually invoked are listed; none described as invoked when they were not.
- [ ] State file updated at every phase transition (not only at the end).

## Common mistakes

- Trusting a stale `IN_PROGRESS` from a previous session → reconcile with evidence first.
- Pasting whole documents into assignments → link them; context costs tokens and dilutes focus.
- Writing the specialist's answer yourself when delegation fails → use the sequential fallback.
- Letting two developers edit the same DTO file "quickly" in parallel → sequence or split ownership.
- Recording "tests pass" from a developer summary without command output → mark unverified.

## Output contract

- Updated `docs/delivery/CURRENT_STATE.md` following [delivery-state-format.md](../../../docs/engineering/delivery-state-format.md).
- Updated `docs/delivery/iterations/ITER-##.md`.
- Reports filed in `docs/delivery/reports/`.
- Chat summary: agents invoked (actual), statuses, gate table, blockers, next action.

## Verification

- `git diff --stat` matches the files listed across completion reports.
- Every status in the state file is from the protocol vocabulary (checked by `node scripts/validate-agent-ecosystem.mjs`).
- A new session can resume from the state file alone.

## References

- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
- [responsibility-matrix.md](../../../docs/agents/responsibility-matrix.md)
- [completion-report.md](../../../docs/templates/completion-report.md)
- VS Code subagents: https://code.visualstudio.com/docs/agents/run/subagents
