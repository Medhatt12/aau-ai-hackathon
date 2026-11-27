# Definition of Ready

A feature or user story is **READY** for implementation when the following hold. Apply proportionally: a lightweight change needs one or two sentences per item; a critical change needs full documentation.

| # | Criterion | Evidence |
|---|---|---|
| 1 | The objective is understood. | Feature spec "Business objective" or story statement |
| 2 | Business value is established. | Value rationale / priority in backlog |
| 3 | Acceptance criteria are defined, measurable and identified (`US-###-AC#`). | Story AC list |
| 4 | Scope is sufficiently clear, including out-of-scope. | Feature spec scope section |
| 5 | Dependencies are identified (other stories, contracts, hardware, data). | Dependencies section |
| 6 | Relevant design requirements are available (user-facing work). | UX spec approved, or "no UI impact" |
| 7 | Relevant architecture decisions are available. | Architecture readiness note / ADRs / contract IDs, or conformance note |
| 8 | Required tools and environments are available, or limitations are documented (e.g. hardware not available → simulated scope). | Environment note in iteration plan |
| 9 | The work can be divided into increments that each end in a demonstrable state. | Slice plan |

Not ready → the orchestrator schedules the missing readiness task (story refinement, contract, UX spec, capability spike) instead of starting implementation.

Avoid over-specification: do not require ADRs, UX specs or test plans that carry no decision or risk for the change.
