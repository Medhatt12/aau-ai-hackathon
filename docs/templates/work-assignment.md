# Work Assignment — <TASK-ID>

> Sent by the orchestrator to one specialist agent. Must be self-contained: the agent does not see the orchestrator's conversation.

## Task identity
| Field | Value |
|---|---|
| Task ID | `ITER-##-T##` |
| Feature / Story | `FEAT-###` / `US-###` |
| Iteration | `ITER-##` |
| Assigned agent | `<agent-name>` |
| Delivery mode | lightweight / standard / critical |
| Correction cycle | n/a or `c#` (with previous report link) |

## Objective
<One verifiable outcome, e.g. "POST /api/bookings rejects overlapping bookings for the same room with 409 and problem code BOOKING_CONFLICT.">

## Context
- Acceptance criteria: `US-###-AC1`, `US-###-AC2` (paste the AC text)
- Requirements: <link to feature spec>
- Architecture/contracts: <ADR links>, `<kind>:<name>@v#` <link>
- UX spec: <link or N/A>
- Relevant code: <paths>

## Scope
- MAY change: <explicit file/folder allow-list>
- MUST NOT change: <deny-list, e.g. shared contracts, other modules, CURRENT_STATE.md>

## Constraints
- <technical / product / security / privacy constraints>
- Do not commit, push, or delegate to other agents.

## Dependencies
- Requires: <task IDs, agreed interfaces>
- Blocks: <task IDs>

## Deliverables
- <files, artifacts, findings>

## Verification
- Run: `<exact commands>`
- Evidence to return: <test summaries, screenshots, logs>

## Completion report
Return a completion report using `docs/templates/completion-report.md`. Report unexecuted checks as `NOT_RUN` with a reason.
