# Definition of Done

A feature or iteration is **DONE** only when all applicable items are true and evidenced. Only the orchestrator sets `DONE`.

| # | Criterion | Gate | Evidence |
|---|---|---|---|
| 1 | Approved functionality is implemented. | C | completion reports, diff |
| 2 | Acceptance criteria are satisfied. | E | QA report AC traceability |
| 3 | Relevant components are integrated. | F | integration report |
| 4 | Relevant automated tests are implemented. | C | test files mapped to AC |
| 5 | Applicable tests were executed successfully. | C/E | commands + result summaries |
| 6 | Relevant builds succeed. | C/F | build output |
| 7 | Independent code review is complete. | D | `REV-*` report `APPROVED` |
| 8 | Mandatory findings are resolved (no open BLOCKER/CRITICAL/MAJOR). | D | re-review report |
| 9 | Security requirements are satisfied. | D | `SEC-*` report or `NOT_APPLICABLE` reason |
| 10 | UI/UX requirements are satisfied where applicable. | D | `UXR-*` report |
| 11 | Application startup is verified. | F | integration report |
| 12 | Relevant end-to-end workflows work. | E/F | E2E results |
| 13 | No known blocking regression remains. | E/F | regression suite results |
| 14 | Documentation is updated. | C | changed docs listed |
| 15 | Product Owner acceptance is recorded. | G | PO verdict `ACCEPTED` |
| 16 | Delivery status is updated. | — | `CURRENT_STATE.md`, backlog |
| 17 | A working demonstration is available. | G | demo script / evidence |

## Hardware and simulation

- If physical hardware is unavailable, simulation verification is reported as `SIMULATED` and never as physical hardware verification.
- An accepted simulated MVP may be `DONE` only if the approved product scope explicitly allows simulation for that feature.

## Deferred items

`MINOR` findings and known limitations may remain when recorded in the delivery report with an owner. Anything that blocks a workflow cannot be deferred.
