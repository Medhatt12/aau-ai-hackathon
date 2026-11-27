---
name: release-validation
description: Release/iteration readiness procedure owned by integration-engineer with qa-engineer - clean-checkout build, full startup of the integrated stack, migrations from an empty database and from the previous version, smoke tests, regression suite for all previously ACCEPTED critical workflows, real-time paths with simulator and (if available) hardware evidence classes, configuration check, known limitations, and a PASS / FAIL / BLOCKED integration report. Use when an iteration or feature increment is about to be marked VERIFIED/DONE, before a demo or tag, or when Gate F (integration) must be evaluated.
argument-hint: <ITER-## or FEAT-###>
---

# Release Validation

## Purpose

Prove, from a clean state, that the integrated increment builds, starts, migrates, and still performs every previously accepted critical workflow. The result is an `INT-<ITER or FEAT>` report with evidence that decides Gate F; nothing is marked complete by merging components that do not work together.

## When to use

- End of an iteration or vertical slice before `VERIFIED`/`DONE` (`integration-engineer` leads, `qa-engineer` co-owns regression/smoke evidence).
- Before `demo-preparation` or any release tag.
- After a cross-component defect fix (`defect-resolution`).
- Do not use for: single-component tests (`automated-testing`, `integration-testing`), code quality judgement (`code-review`).

## Prerequisites

- All features in scope have `APPROVED` reviews and `PASS` QA reports (`REV-*`, `SEC-*` if applicable, `QA-*`).
- Iteration plan `docs/delivery/iterations/ITER-##.md` and the list of `ACCEPTED` critical workflows in `docs/delivery/CURRENT_STATE.md`.
- Previous release reference (tag/commit) for upgrade-migration checks.
- Podman available (machine running on Windows/macOS) with podman-compose; hardware access stated (none / `HW-PHYSICAL` / `HW-REMOTE`).
- If an input is missing, record it; missing review/QA approvals → verdict `BLOCKED`.

## Procedure

1. **Freeze the candidate:** record commit SHA and branch; no changes during validation.
2. **Clean checkout build:** fresh clone or `git clean -xfd` in a disposable worktree (`git worktree add`); run every component's build and test command exactly as documented; record outputs.
3. **Configuration check:** compare `.env.example` with variables actually read by the code; verify no secrets committed; verify defaults are safe for the demo/target profile in [delivery-modes.md](../../../docs/engineering/delivery-modes.md).
4. **Start the integrated stack:** `podman compose --profile simulator up --build -d`, then poll until all services are `healthy`; capture `podman compose ps` and startup logs (no unexpected errors/warnings).
5. **Migrations:**
   - From empty: remove the data volume, start, confirm schema created and seed applied.
   - From previous version: start the previous release with its data, then upgrade to the candidate on the same volume; confirm existing data intact and app functional.
6. **Smoke tests:** health endpoints, frontend loads, login/role access if present, one read and one write per module.
7. **Regression suite:** run the tagged regression tests (unit/integration/E2E) covering every `ACCEPTED` critical workflow; list each workflow with result. Any failure → `FAIL` with `DEF-###`.
8. **Real-time paths:** run simulator scenarios end-to-end (device → broker → backend → persistence → push → UI); measure against stated latency budgets. Label evidence `SIMULATED`.
9. **Hardware (if available):** repeat the critical real-time path with the device; label `HW-PHYSICAL` or `HW-REMOTE`. If unavailable, report hardware checks `NOT_RUN` — never substitute simulator evidence.
10. **Contract compatibility:** confirm every producer/consumer uses the same contract major versions (`mqtt:*`, `http:*`, `signalr:*`).
11. **Known limitations:** list deferred `MINOR` findings, `NOT_RUN` checks, open risks, simulated-only capabilities.
12. **Verdict:** `PASS` only if all mandatory checks `PASSED`; `FAIL` if any check failed; `BLOCKED` if a check could not be executed for reasons outside the team's control or prerequisites are missing. Return the report to the `orchestrator`.

## Engineering checklist

- [ ] Candidate SHA recorded; validation done on a clean checkout.
- [ ] All component builds/tests re-run, not copied from earlier reports.
- [ ] Stack healthy from scratch; logs reviewed.
- [ ] Migrations verified from empty and from previous version.
- [ ] Every `ACCEPTED` critical workflow has a regression result.
- [ ] Every hardware-related result labelled with its evidence class.
- [ ] Known limitations explicitly listed.
- [ ] Verdict consistent with check results.

## Common mistakes

- Validating on the developer's warm environment → clean checkout and fresh volumes.
- Testing only the new feature → regress all accepted critical workflows.
- Skipping upgrade migration because "MVP" → data loss shows up at the demo; test it.
- Reporting `PASS` with checks `NOT_RUN` and no limitation entry → list them; decide `BLOCKED` if mandatory.
- Merging an incompatible component and marking the iteration complete → `FAIL`; fix via `defect-resolution`.
- Simulator results written as "tested on device" → evidence class `SIMULATED`.

## Output contract

- Integration report `INT-<ITER or FEAT>` using [integration-report.md](../../../docs/templates/integration-report.md), returned to the `orchestrator` and filed at `docs/delivery/reports/INT-<ITER or FEAT>.md`.
- Required: candidate SHA, environment, each check with command and result (`PASSED` | `FAILED` | `NOT_RUN` | `NOT_APPLICABLE` | `BLOCKED`), evidence class per hardware-related check, regression workflow table, known limitations, defects raised (`DEF-###`), verdict `PASS` | `FAIL` | `BLOCKED`.
- Startup/procedure updates in `docs/integration/` (integration-engineer only).

## Verification

- Another agent can repeat the report's commands from the recorded SHA and obtain the same results.
- No `PASS` verdict with any `FAILED` mandatory check.
- Orchestrator cross-checks report IDs (`REV`, `QA`, `INT`) before setting `VERIFIED`.

## References

- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gate F
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [delivery-modes.md](../../../docs/engineering/delivery-modes.md)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — verdicts, evidence classes
- https://docs.podman.io/en/latest/markdown/podman-compose.1.html
- https://learn.microsoft.com/ef/core/managing-schemas/migrations/
- https://git-scm.com/docs/git-worktree
