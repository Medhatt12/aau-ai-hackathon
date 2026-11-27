---
name: defect-resolution
description: End-to-end defect workflow used by the fix-defect entry point - intake as DEF-### with the defect report template, reproduction (failing automated test first when feasible), severity and priority triage (product-owner for priority, security-engineer for security defects), root cause analysis identifying the owning module and agent, fix by the owning specialist, regression test, independent code review, QA verification, integration check for cross-component defects, and closure with evidence. Use when a bug, failed check, QA/integration FAIL, flaky test or production-like incident is reported, or when deciding whether a defect can be closed.
argument-hint: <DEF-### or short defect description>
---

# Defect Resolution

## Purpose

Resolve defects through a controlled, evidence-based flow so that every fix is proven, reviewed and protected against recurrence. A defect is never marked fixed without reproduction evidence before and after the fix.

## When to use

- A defect is reported by a human, QA (`FAIL`), integration (`FAIL`), review, CI, or a flaky test is quarantined.
- Agents: `orchestrator` (intake, ID, routing, state), `qa-engineer` (reproduction, verification), `product-owner` (priority), `security-engineer` (security defects), owning specialist (fix), `code-reviewer` (review), `integration-engineer` (cross-component check).
- Do not use for: new features or changed requirements (route to `product-owner` as a story), review findings still inside an open review cycle (handled in the `code-review` loop).

## Prerequisites

- Report details: observed vs expected behaviour, steps, environment, SHA, logs/screenshots, evidence class (`SIMULATED`/`HW-PHYSICAL`/`HW-REMOTE`) for device-related issues.
- Access to the stack and test suites. If information is missing, attempt reproduction from available evidence first; ask the reporter via the orchestrator only for what cannot be inferred.

## Procedure

1. **Intake (orchestrator):** assign the next `DEF-###`, create the report from [defect-report.md](../../../docs/templates/defect-report.md), link affected `FEAT-###`/`US-###-AC<n>`/contract IDs, set status `NOT_STARTED`.
2. **Reproduce (qa-engineer or owning specialist):** reproduce on the recorded SHA; capture exact steps and output. Write a failing automated test at the lowest feasible level (`automated-testing`, `integration-testing`, `end-to-end-testing`). If not reproducible, record attempts and environment; status `BLOCKED` pending information — do not "fix" blindly.
3. **Triage:** severity by impact (`BLOCKER`…`SUGGESTION` scale per the protocol); priority by `product-owner`; any confidentiality/integrity/availability or auth issue goes to `security-engineer`, who owns severity and disclosure handling.
4. **Root cause analysis:** apply 5 whys from symptom to cause; identify the owning module, the violated AC/contract/ADR, and why existing tests missed it. Record the owning agent.
5. **Assign the fix (orchestrator):** work assignment ([work-assignment.md](../../../docs/templates/work-assignment.md)) to the owning specialist with an allow-list limited to the root-cause area; cross-module fixes need agreed contracts first (`architect`).
6. **Fix:** minimal change addressing the root cause, not the symptom; the failing test now passes; tag it as regression with the defect ID (`automated-testing`). Run the relevant suites; return a completion report with status `READY_FOR_REVIEW`.
7. **Independent review:** `code-review` (`REV-<FEAT or DEF>-c<n>`); security defects also get `SEC-*` review. Max 3 correction cycles, then escalate.
8. **QA verification:** `qa-engineer` re-executes the original reproduction steps on the fixed SHA and runs the regression suite; verdict `PASS`/`FAIL`.
9. **Integration check:** if more than one component, contract or the device path is involved, `integration-engineer` validates the integrated path (`release-validation` scope as needed); hardware defects verified with the same evidence class as reported, otherwise state the difference.
10. **Close:** orchestrator records evidence links (failing-before, passing-after, `REV`, `QA`, `INT`) and status in `docs/delivery/CURRENT_STATE.md`; follow-up actions (e.g. missing test category, documentation) become tasks or `RISK-###`.

### Severity guidance

| Severity | Typical defect |
|---|---|
| `BLOCKER` | Stack does not start, data loss/corruption, accepted critical workflow unusable, exploitable security flaw |
| `CRITICAL` | Core AC violated without workaround; real-time path silently drops data |
| `MAJOR` | AC violated with workaround; wrong result in a secondary flow |
| `MINOR` | Cosmetic or low-impact deviation; may be deferred only with owner via `DEC-###` |
| `SUGGESTION` | Improvement, not a defect — route to `product-owner` backlog |

For regressions with an unknown origin, use `git bisect run <test command>` with the new failing test to find the introducing commit.

## Engineering checklist

- [ ] `DEF-###` created from the template with SHA, steps, expected/actual, evidence class.
- [ ] Reproduction evidence captured before any fix.
- [ ] Failing automated test exists (or documented reason why infeasible).
- [ ] Root cause and owning module/agent recorded.
- [ ] Regression test tagged with the defect ID passes after the fix.
- [ ] Review `APPROVED`, QA `PASS`, integration `PASS` when cross-component.
- [ ] Closure recorded by the orchestrator with evidence links.

## Common mistakes

- Fixing the symptom (null check, retry, catch-all) → fix the root cause found by RCA.
- Closing because "cannot reproduce anymore" → record as not reproducible with attempts; do not mark fixed.
- Fix and unrelated refactor in one change → keep the diff minimal; refactors are separate tasks.
- Developer verifies their own fix as QA → independent `qa-engineer` verification.
- Reproducing a device defect only in the simulator and calling it verified on hardware → state the evidence class difference.
- Lowering severity to meet a deadline → severity reflects impact; priority/deferral is a `product-owner` decision recorded as `DEC-###`.

## Output contract

- `DEF-###` report ([defect-report.md](../../../docs/templates/defect-report.md)) with: reproduction evidence, severity, priority, RCA, owning agent, fix reference (SHA/diff), regression test name, report IDs (`REV`, `SEC`, `QA`, `INT`), closure evidence.
- Completion report from the fixing specialist ([completion-report.md](../../../docs/templates/completion-report.md)).
- State updates only by the `orchestrator` in `docs/delivery/CURRENT_STATE.md`; reports filed under `docs/delivery/reports/`.

## Verification

- Checking out the pre-fix SHA makes the regression test fail; the fixed SHA makes it pass.
- The original reproduction steps no longer show the defect in the reported environment/evidence class.
- Regression suite passes; linked review/QA/integration verdicts are present.

## References

- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — IDs, severities, review loop
- [quality-gates.md](../../../docs/engineering/quality-gates.md)
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [git-collaboration.md](../../../docs/engineering/git-collaboration.md)
- https://git-scm.com/docs/git-bisect
