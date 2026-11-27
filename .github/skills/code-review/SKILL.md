---
name: code-review
description: Independent, evidence-based code review of an actual diff against acceptance criteria, ADRs and contracts, producing a REV-<FEAT>-c<cycle> report with severity-ranked findings and an APPROVED / CHANGES_REQUIRED / BLOCKED verdict. Use when a work item is READY_FOR_REVIEW, when a correction cycle (c2/c3) needs re-review, when Gate D (independent review) must be evaluated, or when a defect fix needs independent review before QA verification.
argument-hint: <FEAT-### or DEF-###> [base-ref] [cycle]
---

# Code Review

## Purpose

Provide an independent, reproducible judgement on whether a change is correct, safe and maintainable enough to proceed to QA. The review is based on the actual diff and actual build/test output, never on the developer's summary. The reviewer reports findings; the owning developer corrects them.

## When to use

- A completion report sets a task to `READY_FOR_REVIEW` (primary agent: `code-reviewer`).
- Re-review after corrections (cycle `c2`, `c3`).
- Gate D evaluation in [quality-gates.md](../../../docs/engineering/quality-gates.md).
- Do not use for: threat modelling or deep security assessment (hand to `security-engineer`), performance measurement (use `performance-review`), functional verification of a running system (use `end-to-end-testing` / `qa-engineer`), UX review (`ux-designer`).

## Prerequisites

- Work assignment and completion report for the task (`FEAT-###`, `US-###-AC<n>`, `ITER-##-T##`).
- Linked acceptance criteria, ADRs (`docs/architecture/decisions/`), contracts (`docs/architecture/contracts/`), UX spec if UI changes.
- Base ref for the diff (default: merge-base with the integration branch per [git-collaboration.md](../../../docs/engineering/git-collaboration.md)).
- If a linked artifact is missing: inspect code and history first, record the assumption in the report, and use `BLOCKED` only if the gap makes correctness unjudgeable.

## Procedure

1. **Obtain the actual diff.** Run `git --no-pager diff --stat <base>...HEAD` and `git --no-pager diff <base>...HEAD` (or `git --no-pager diff --staged` for uncommitted work). Record base and head SHAs.
2. **Check scope.** Compare changed files to the assignment allow-list. Files outside it are a `scope` finding unless justified in the completion report.
3. **Read the intent.** Read each linked AC, ADR and contract. Build a table: AC ID → code location → test that proves it.
4. **Get real build/test evidence.** Run the repository build and test commands (or read CI logs for the exact head SHA). Record command, exit code, pass/fail/skip counts. Missing evidence is `NOT_RUN`, never assumed `PASSED`.
5. **Review each dimension**, recording findings as you go:
   - Correctness vs AC, including edge cases, invalid input, boundary values.
   - Architecture: module boundaries, dependency direction, no cross-module data access, ADR compliance.
   - Concurrency and transactions: shared mutable state, sync-over-async, fire-and-forget tasks, transaction scope, idempotent message handlers.
   - Error handling: no swallowed exceptions, consistent problem responses, bounded retries.
   - API/contract compatibility: breaking HTTP, SignalR or MQTT payload changes require a new contract major version.
   - Security-sensitive code (authn/z, input parsing, secrets, crypto, external message input): flag for `security-engineer`; do not sign off security yourself.
   - Test quality: tests would fail without the change, every test asserts, no newly skipped/disabled tests without a recorded `DEF-###`, deterministic time and randomness.
   - Unnecessary complexity: dead code, speculative abstractions, duplicated logic.
   - Performance risks: N+1 queries, unbounded collections, allocations on hot paths.
   - Regressions and unrelated changes mixed into the diff.
6. **Write findings** in the format below. Preferences not backed by a standard, ADR or AC are `SUGGESTION`.
7. **Decide the verdict.** Any open `BLOCKER`/`CRITICAL`/`MAJOR` → `CHANGES_REQUIRED`. Missing information/evidence preventing judgement → `BLOCKED`. Otherwise `APPROVED`, listing open `MINOR` items for an explicit deferral decision.
8. **Return the report** to the `orchestrator`. Do not edit code, commit or push.

### Finding format

| Field | Content |
|---|---|
| ID | `REV-<FEAT>-c<cycle>-F##` (e.g. `REV-FEAT-014-c1-F03`) |
| Severity | `BLOCKER` \| `CRITICAL` \| `MAJOR` \| `MINOR` \| `SUGGESTION` |
| Category | correctness, architecture, concurrency, error-handling, compatibility, security, tests, complexity, performance, regression, scope |
| Location | `path/to/file.ext:line` |
| Description, Evidence, Impact | What is wrong; proof (diff excerpt, test output, AC text); consequence |
| Recommended correction | Concrete, minimal change |

### Re-review (cycles c2, c3)

1. Diff from the previously reviewed head SHA to the new head, plus the full diff against base.
2. Mark every previously open mandatory finding `RESOLVED`, `PARTIALLY_RESOLVED` or `NOT_RESOLVED` with evidence.
3. Review the new diff on all dimensions; new findings are numbered under the new cycle ID.
4. Re-open a resolved finding only with new evidence. If mandatory findings remain after `c3`, return `CHANGES_REQUIRED` and state that escalation is required per the review loop.

## Engineering checklist

- [ ] Base and head SHAs recorded; full diff read.
- [ ] Every AC mapped to code and at least one test, or flagged.
- [ ] Build and tests executed (or CI log for the same SHA) with actual results recorded.
- [ ] Files outside the allow-list flagged or justified.
- [ ] Security-sensitive changes explicitly handed to `security-engineer`.
- [ ] No new skipped/disabled tests without `DEF-###` and owner.
- [ ] Every finding has ID, severity, category, file:line, evidence and correction.
- [ ] Verdict consistent with open severities.

## Common mistakes

- Reviewing the completion report instead of the diff → run `git diff` yourself.
- Style preferences raised as `MAJOR` → mandatory only if they violate [engineering-standards.md](../../../docs/engineering/engineering-standards.md), an ADR or an AC; else `SUGGESTION`.
- Accepting "tests pass" without checking that the tests exercise the changed logic → read the assertions.
- Fixing the code yourself → reviewers never edit code; write the finding.
- Vague findings ("improve error handling") → cite file:line and a concrete correction.
- Approving with an open `MAJOR` because of time pressure → not allowed; the orchestrator escalates.
- Ignoring unrelated refactors in the diff → raise a `scope` finding; they hide regressions.

## Output contract

- Report `REV-<FEAT>-c<cycle>` using [code-review-report.md](../../../docs/templates/code-review-report.md), returned to the `orchestrator` and filed at `docs/delivery/reports/REV-<FEAT>-c<cycle>.md`.
- Required content: base/head SHA, files reviewed, commands and actual results, AC traceability table, findings table, prior-finding status (c2+), security hand-off note, verdict `APPROVED` | `CHANGES_REQUIRED` | `BLOCKED`.

## Verification

- Every finding is reproducible from the cited SHA and file:line.
- No `APPROVED` report contains an open `BLOCKER`/`CRITICAL`/`MAJOR`.
- `git status` shows no modifications made by the reviewer.

## References

- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — review loop, severities, IDs
- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gate D
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [engineering-standards.md](../../../docs/engineering/engineering-standards.md)
- https://google.github.io/eng-practices/review/reviewer/
- https://git-scm.com/docs/git-diff
