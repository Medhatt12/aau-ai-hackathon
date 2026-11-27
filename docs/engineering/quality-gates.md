# Quality Gate Policy

Gates are checked at feature boundaries (and, for F and G, at iteration boundaries). A feature cannot reach `DONE` unless every applicable gate is `PASSED`. A gate may be `NOT_APPLICABLE` only with a recorded reason (for example, Gate B for a change that conforms to existing architecture). A gate whose mandatory check could not be executed is `BLOCKED` or `NOT_RUN` — never `PASSED`.

| Gate | Owner of evidence | Decided by | Deterministic checks (CI where available) | Judgment checks (agents) |
|---|---|---|---|---|
| **A Product readiness** | product-owner | orchestrator | — | objective clear; AC measurable with IDs; scope and out-of-scope defined; dependencies identified |
| **B Architecture readiness** | architect | orchestrator | contract schema validation (when contracts are machine-readable) | constraints satisfied; shared contracts agreed and versioned; significant decisions in ADRs; security implications understood |
| **C Implementation quality** | developers | orchestrator | build succeeds; unit/integration tests pass; lint/format checks pass; no new vulnerable dependencies | tests exist per AC; no unrelated changes; dependencies justified; repository standards followed |
| **D Independent review** | code-reviewer, security-engineer, ux-designer | orchestrator | — | required reviews `APPROVED`; no open BLOCKER/CRITICAL/MAJOR; no unresolved critical security finding; architecture deviations resolved or approved |
| **E Functional verification** | qa-engineer | orchestrator | acceptance/E2E/regression suites pass | every AC verified with evidence; error scenarios verified; user workflows function |
| **F Integration** | integration-engineer | orchestrator | clean build of all components; stack starts with healthy services; migrations apply; E2E smoke | components communicate; integrated workflow demonstrable; accepted critical functionality still works |
| **G Product acceptance** | product-owner | product-owner (cannot override failed C–F) | — | business value confirmed; MVP scope delivered; limitations documented; demo evidence available |

## Measurability rules

- Every check has a command, report ID, or document link as evidence.
- "Tests pass" means: the command, the summary line (counts), and the commit it ran on.
- Coverage percentages are informative, not a gate, unless the human sets a threshold.
- Hardware checks state the evidence class (`HW-PHYSICAL`, `HW-REMOTE`, `SIMULATED`). Simulated evidence passes a hardware gate only if the accepted scope explicitly allows a simulated MVP.

## Gate application by delivery mode

| Gate | Lightweight | Standard | Critical |
|---|---|---|---|
| A | short AC in assignment | required | required + human scope confirmation |
| B | conformance note | when architecture is touched | required + ADR + threat model update |
| C | required | required | required |
| D | code review | code (+ security/UX as applicable) | code + security + architect compliance |
| E | developer tests suffice for non-behavioral changes | required | required incl. abuse/negative cases |
| F | smoke if cross-component | required | required + human approval before merge |
| G | PO confirmation | required | required + human sign-off |

## Correction loop limit

Maximum three correction cycles per gate per feature. After the third failure the orchestrator marks the item `BLOCKED` and escalates with options. See [collaboration-protocol.md](../agents/collaboration-protocol.md#5-review-and-correction-loop).

## Deterministic enforcement

See [enforcement.md](enforcement.md) for which checks are automated today and which are planned for Iteration 0.
