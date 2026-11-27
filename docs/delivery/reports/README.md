# Reports

Immutable reports filed by the orchestrator from agent results:

| Prefix | Report | Template |
|---|---|---|
| `REV-FEAT-###-c#` | Code review | [code-review-report.md](../../templates/code-review-report.md) |
| `SEC-FEAT-###-c#` | Security review | [security-review-report.md](../../templates/security-review-report.md) |
| `UXR-FEAT-###-c#` | UX review | code-review report structure, UX categories |
| `QA-FEAT-###` | QA verification | [test-plan.md](../../templates/test-plan.md) results section |
| `INT-ITER-##` / `INT-FEAT-###` | Integration validation | [integration-report.md](../../templates/integration-report.md) |
| `DR-ITER-##` / `DR-FEAT-###` | Delivery report | [delivery-report.md](../../templates/delivery-report.md) |
| `DEMO-ITER-##` | Demo script and evidence | [demo-script template](../../../.github/skills/demo-preparation/templates/demo-script.md) |

Evidence files (screenshots, traces, logs) go to `evidence/<report-id>/`. Do not edit a filed report; file a new cycle instead.
