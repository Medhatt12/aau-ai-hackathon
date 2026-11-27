# Agent Collaboration Protocol

This protocol is binding for every agent in [.github/agents/](../../.github/agents/). It defines identifiers, status vocabulary, the delegation (work assignment) format, the completion report format, the review/correction loop and conflict resolution.

## 1. Stable identifiers

| Artifact | Format | Example | Owner |
|---|---|---|---|
| Epic | `EPIC-###` | `EPIC-002` | product-owner |
| Feature | `FEAT-###` | `FEAT-014` | product-owner |
| User story | `US-###` | `US-031` | product-owner |
| Acceptance criterion | `<story>-AC<n>` | `US-031-AC2` | product-owner |
| Business rule | `BR-###` | `BR-007` | product-owner |
| Iteration | `ITER-##` | `ITER-01` | orchestrator |
| Task | `<iteration>-T##` | `ITER-01-T04` | orchestrator |
| Architecture decision | `ADR-####` | `ADR-0003` | architect |
| Contract | `<kind>:<name>@v<major>` | `mqtt:telemetry@v1` | architect (iot-engineer for MQTT detail) |
| Review report | `REV-<FEAT>-c<cycle>` | `REV-FEAT-014-c2` | code-reviewer |
| Security report | `SEC-<FEAT>-c<cycle>` | `SEC-FEAT-014-c1` | security-engineer |
| UX review | `UXR-<FEAT>-c<cycle>` | `UXR-FEAT-014-c1` | ux-designer |
| Finding | `<report>-F##` | `REV-FEAT-014-c2-F03` | report author |
| QA report | `QA-<FEAT>` | `QA-FEAT-014` | qa-engineer |
| Integration report | `INT-<ITER or FEAT>` | `INT-ITER-01` | integration-engineer |
| Defect | `DEF-###` | `DEF-009` | orchestrator (triage) |
| Risk | `RISK-###` | `RISK-004` | orchestrator |
| Open decision | `DEC-###` | `DEC-012` | orchestrator (records), decision owner (resolves) |
| Hardware test case | `<FEAT>-HW-TC##` | `FEAT-020-HW-TC03` | embedded-engineer / qa-engineer |
| Threat-model entry | `TM-##` | `TM-07` | security-engineer |

Never reuse or renumber an identifier. Superseded items are marked `SUPERSEDED by <id>`.

## 2. Status vocabulary

Work item status (tasks, stories, features, iterations):

| Status | Meaning | Set by |
|---|---|---|
| `NOT_STARTED` | Planned, no work performed. | orchestrator |
| `IN_PROGRESS` | Assigned and being worked on. | orchestrator |
| `READY_FOR_REVIEW` | Implementation reports its own checks passing; awaiting independent review. | implementing agent (via completion report) |
| `CHANGES_REQUIRED` | Independent review, QA or integration found mandatory issues. | orchestrator, based on a reviewer verdict |
| `VERIFIED` | Review approved **and** QA verified **and** integration verified. | orchestrator, based on reports |
| `ACCEPTED` | Product Owner accepted the increment. | orchestrator, based on PO verdict |
| `BLOCKED` | Cannot proceed; blocker and owner recorded. | any agent (reported), orchestrator (records) |
| `DONE` | All applicable gates A–G passed and delivery state updated. | orchestrator only |

Verdicts (not statuses):

- Code/security/UX review: `APPROVED` | `CHANGES_REQUIRED` | `BLOCKED`
- QA and integration: `PASS` | `FAIL` | `BLOCKED`
- Product acceptance: `ACCEPTED` | `REJECTED` | `BLOCKED`
- Individual check result: `PASSED` | `FAILED` | `NOT_RUN` | `NOT_APPLICABLE` | `BLOCKED`

Hardware capability status (capability log only, not a work status): `VERIFIED` | `UNVERIFIED` | `NOT_SUPPORTED`.

Evidence class for hardware-related verification: `HW-PHYSICAL` (local board), `HW-REMOTE` (remote board), `SIMULATED` (simulator). Never relabel one class as another.

Finding severity: `BLOCKER` > `CRITICAL` > `MAJOR` > `MINOR` > `SUGGESTION`. `BLOCKER`, `CRITICAL` and `MAJOR` prevent approval. `MINOR` may be deferred only when recorded in the delivery state as an accepted deferral with an owner.

## 3. Work assignment (delegation) format

The orchestrator sends every delegation using [work-assignment.md](../templates/work-assignment.md). Required sections:

1. **Task identity** — feature, story, iteration, task ID, assigned agent, delivery mode.
2. **Objective** — the exact outcome required, phrased as a verifiable result.
3. **Context** — links to requirements, ADRs, contracts, UX specs and relevant existing code. Link instead of pasting; paste only small, essential excerpts.
4. **Scope** — files/modules the agent MAY change (allow-list) and MUST NOT change.
5. **Constraints** — technical, product, security, privacy constraints.
6. **Dependencies** — prior work and agreed interfaces (with contract IDs).
7. **Deliverables** — files, artifacts or findings expected.
8. **Verification** — commands to run and evidence to return.
9. **Completion report** — "Return a completion report using docs/templates/completion-report.md".

A subagent does not see the orchestrator's conversation. The assignment must be self-contained.

## 4. Completion report format

Every specialist ends its work with [completion-report.md](../templates/completion-report.md):

- Summary, status (from section 2), files changed, decisions made (with IDs), tests executed with **actual** command and **actual** result, acceptance criteria status per AC ID, known limitations, blockers, recommended follow-up.
- A check that was not executed is reported as `NOT_RUN` with the reason. It is never reported as `PASSED`.
- Claims are backed by evidence: command output excerpts, file/line references, or report IDs.

## 5. Review and correction loop

```mermaid
flowchart LR
  I[Implementation READY_FOR_REVIEW] --> R{Independent reviews}
  R -- all APPROVED --> QA[QA verification]
  R -- CHANGES_REQUIRED --> C[Responsible developer corrects]
  C --> T[Re-run relevant tests]
  T --> R
  R -- cycle 3 still failing --> E[Escalate to human with options]
  QA -- FAIL --> C
  QA -- PASS --> INT[Integration validation]
  INT -- FAIL --> C
  INT -- PASS --> PO[Product acceptance]
```

Rules:

- Reviewers evaluate the actual diff (`git diff`) and actual test output, not the developer's summary.
- Reviewers never fix findings. Findings go back to the owning developer via the orchestrator.
- Each correction cycle increments the cycle number (`c1`, `c2`, `c3`). The re-review checks every previously open mandatory finding plus the new diff.
- **Maximum three correction cycles per feature per gate.** After the third unsuccessful cycle the orchestrator stops, marks the item `BLOCKED`, and escalates with a recommended resolution.
- A reviewer may reject a finding's resolution only with new evidence; preferences are `SUGGESTION`.

## 6. Ownership and decision rights

See [responsibility-matrix.md](responsibility-matrix.md) for the full RACI. Summary:

| Decision area | Decision owner | Cannot be overridden by |
|---|---|---|
| Product direction, business rules, priority, functional acceptance | product-owner (within approved vision) | developers, reviewers |
| Architecture, module boundaries, technical contracts, ADRs | architect | developers, product-owner |
| User experience, visual direction, interaction specs | ux-designer | developers |
| Implementation approach inside approved constraints | responsible developer | — |
| Code review findings | code-reviewer | developers |
| Security findings | security-engineer | product-owner, orchestrator |
| Functional verification | qa-engineer | developers |
| Integration/release readiness evidence | integration-engineer | developers |
| Coordination, sequencing, delivery state, gate enforcement | orchestrator | specialists |
| Significant scope change, destructive/irreversible operations, external deployment, unresolved strategic conflicts | **human project owner** | everyone |

## 7. Conflict resolution

1. Identify the exact disagreement and the artifacts involved (requirement ID, ADR, contract, finding ID).
2. Check approved decisions: product docs, ADRs, contracts, UX specs.
3. Evaluate evidence (test output, documentation, measurements). Opinions without evidence carry no weight.
4. Ask the decision owner from section 6 for a ruling.
5. Record the resolution as `DEC-###` in [CURRENT_STATE.md](../delivery/CURRENT_STATE.md) (or as an ADR if architectural).
6. Escalate to the human project owner when the conflict is high-impact, irreversible, crosses two decision owners who disagree, or is unresolved after one exchange.

Approved architecture or business requirements are never silently changed. A change is proposed, decided by the owner, and recorded.

## 8. Shared-file and concurrency rules

- `docs/delivery/CURRENT_STATE.md` and `docs/delivery/iterations/*` are written **only by the orchestrator**. Other agents report state in their completion report.
- `docs/product/**` (backlog, feature specifications) is written **only by the product-owner**.
- `docs/architecture/**` (overview, contracts, ADRs) is written **only by the architect**, except contract detail sections explicitly delegated to the iot-engineer.
- `docs/ux/**` is written **only by the ux-designer**; `docs/security/**` only by the security-engineer; `docs/quality/**` only by the qa-engineer; `docs/integration/**` only by the integration-engineer.
- Review, QA and integration reports are returned to the orchestrator, which files them under `docs/delivery/reports/`.
- Parallel implementation is allowed only when assigned file allow-lists do not overlap and every shared interface is already agreed (contract ID exists). Otherwise run sequentially.
- No agent commits, pushes, merges, publishes or deploys unless the human explicitly authorized that action for the current task.

## 9. Repository documentation map

| Path | Content | Writer |
|---|---|---|
| `docs/product/` | product brief, vision, personas, roadmap, `backlog.md`, `features/FEAT-###-<slug>.md` | product-owner |
| `docs/architecture/` | `overview.md`, `decisions/ADR-####-<slug>.md`, `contracts/<kind>-<name>-v<major>.md` | architect |
| `docs/ux/` | design system, journeys, `specs/FEAT-###-<slug>.md` | ux-designer |
| `docs/security/` | `threat-model.md`, security requirements | security-engineer |
| `docs/quality/` | test strategy, `test-plans/FEAT-###.md` | qa-engineer |
| `docs/integration/` | environment/startup guide, integration procedures | integration-engineer |
| `docs/hardware/` | `capabilities.md`, `build-and-flash.md`, `sensors/`, `verification/` | embedded-engineer |
| `docs/hardware/models/` | model cards with evaluation evidence | edge-ai-engineer |
| `docs/delivery/` | `CURRENT_STATE.md`, `iterations/ITER-##.md`, `reports/` | orchestrator |
| `docs/templates/` | reusable templates | orchestrator (governance changes require human approval) |
