---
name: product-acceptance
description: Guides the product-owner through accepting or rejecting a verified increment - checking each acceptance criterion, business rule, MVP scope item, known limitation and demo evidence (including hardware evidence class), then issuing ACCEPTED, REJECTED or BLOCKED and recording the decision. The product-owner cannot override unresolved BLOCKER/CRITICAL technical or security findings or failed gates. Use when an increment reaches VERIFIED and needs Gate G product acceptance, when preparing or reviewing a demo, or when a previous rejection has been corrected. Do not use for code review, QA verification or integration testing.
argument-hint: "[FEAT-### or ITER-##]"
---

# Product Acceptance

## Purpose

Give a reproducible, evidence-based product verdict on an increment. Acceptance confirms that what was built delivers the approved value; it is not a second QA pass and not a way to waive technical, security or integration gates.

## When to use

- A feature or iteration is `VERIFIED` (code review `APPROVED`, QA `PASS`, integration `PASS`) and Gate G is next.
- Preparing or rehearsing a stakeholder/jury demo.
- Re-evaluating an increment after a `REJECTED` verdict was corrected.

Do not use for: reviewing code (code-reviewer), functional test execution (qa-engineer), environment integration (integration-engineer), scope definition (`mvp-definition`).

## Prerequisites

- Approved AC and `BR-###` for the scope (`docs/product/features/FEAT-###-<slug>.md`).
- `docs/product/mvp.md` (in/out of scope, evidence classes, known limitations).
- Reports from the orchestrator: `REV-<FEAT>-c<n>`, `SEC-<FEAT>-c<n>` (if applicable), `UXR-<FEAT>-c<n>`, `QA-<FEAT>`, `INT-<ITER|FEAT>`, and gate status from [quality-gates.md](../../../docs/engineering/quality-gates.md).
- Demo evidence: recording, screenshots, or a live run in the integration environment, with evidence class.
- If any report is missing, the verdict is `BLOCKED` - do not infer results.

## Procedure

1. **Check gate preconditions.** Confirm Gates C-F are passed and no `BLOCKER`/`CRITICAL`/`MAJOR` finding is open in review, security or QA reports. If any is open, stop with `BLOCKED` and name the finding IDs. The product-owner cannot waive these.
2. **Build the acceptance table**: one row per `US-###-AC<n>` with expected behavior, evidence reference (test ID, report ID, demo step), evidence class, and result `PASSED` / `FAILED` / `NOT_RUN` / `NOT_APPLICABLE`.
3. **Check business rules**: each in-scope `BR-###` has at least one passing AC and observable demo behavior.
4. **Compare with MVP scope**: every in-scope item for this increment is present; nothing out-of-scope was added without a `DEC-###`.
5. **Verify evidence class honesty**: hardware-related AC are demonstrated with the class promised in `mvp.md`. Simulated evidence for an AC that requires `HW-PHYSICAL` means `FAILED` or a recorded scope decision - never relabel.
6. **Review known limitations**: each is documented, visible to users where relevant (e.g., "simulated" badge) and acceptable for the delivery profile. New, undocumented limitations become `DEF-###` candidates.
7. **Exercise the increment** as the primary persona using the demo script; note usability issues as findings for the ux-designer (not as AC failures unless an AC covers them).
8. **Decide the verdict**:
   - `ACCEPTED`: all in-scope AC `PASSED` (or `NOT_APPLICABLE` with reason), gates C-F passed, limitations documented.
   - `REJECTED`: one or more AC/BR fail or scope is missing; list each failing ID with expected vs observed.
   - `BLOCKED`: evidence or reports missing, environment unavailable, or open mandatory technical/security findings.
9. **Record** the acceptance using [delivery-report.md](../../../docs/templates/delivery-report.md) or the acceptance section of the feature spec, and return it to the orchestrator, which sets `ACCEPTED` status and files the record.
10. **Feed back**: rejected items become corrective work or `DEF-###` via the orchestrator; accepted-with-deferral `MINOR` items need an owner and target.

## Engineering checklist

- [ ] All prerequisite reports exist and are referenced by ID.
- [ ] No open `BLOCKER`/`CRITICAL`/`MAJOR` finding in any report.
- [ ] Every in-scope AC has a result and an evidence reference.
- [ ] Every in-scope `BR-###` is demonstrated.
- [ ] Evidence classes match `mvp.md`; nothing relabelled.
- [ ] Known limitations are documented and acceptable for the profile.
- [ ] Verdict uses `ACCEPTED` / `REJECTED` / `BLOCKED` with justification.
- [ ] Acceptance record returned to the orchestrator.

## Common mistakes

- **Accepting on a developer's summary** -> require report IDs and demo evidence.
- **Waiving a security or CRITICAL finding "for the demo"** -> not allowed; escalate to the human project owner if scope must change.
- **Changing AC during acceptance to match the build** -> follow the AC change rule in `user-story-writing`.
- **Scope creep accepted silently** -> extra features need a `DEC-###`; they may carry unreviewed risk.
- **Treating `NOT_RUN` as passed** -> the AC is `NOT_RUN`; verdict is `BLOCKED` or `REJECTED`.
- **Simulated demo presented as live hardware** -> state the evidence class in the record and demo.

## Output contract

- Acceptance record (product-owner) containing: scope (FEAT/ITER IDs), prerequisite report IDs, gate status, AC table, BR coverage, scope comparison, evidence classes, known limitations, deferrals with owners, verdict, date.
- Verdict vocabulary: `ACCEPTED` | `REJECTED` | `BLOCKED`; per-check results: `PASSED` | `FAILED` | `NOT_RUN` | `NOT_APPLICABLE` | `BLOCKED`.
- Filed by the orchestrator under `docs/delivery/reports/`; backlog status updated via `backlog-management`.

## Verification

- Another reviewer can reproduce each `PASSED` result from the referenced evidence.
- Cross-check: report IDs in the record exist under `docs/delivery/reports/` and their verdicts match.
- No AC in the record differs from the approved AC text (or cites a superseding `DEC-###`).
- Gate G criteria in [quality-gates.md](../../../docs/engineering/quality-gates.md) and [definition-of-done.md](../../../docs/engineering/definition-of-done.md) are satisfied.

## References

- Repository: [quality-gates.md](../../../docs/engineering/quality-gates.md), [definition-of-done.md](../../../docs/engineering/definition-of-done.md), [delivery-report.md](../../../docs/templates/delivery-report.md), [defect-report.md](../../../docs/templates/defect-report.md), [acceptance-criteria.md](../../../docs/templates/acceptance-criteria.md)
- Protocol: [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) (verdicts, severities, decision rights)
- Related skills: [user-story-writing](../user-story-writing/SKILL.md), [mvp-definition](../mvp-definition/SKILL.md)
