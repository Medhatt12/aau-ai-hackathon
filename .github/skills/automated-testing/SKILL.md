---
name: automated-testing
description: Risk-based automated test strategy covering unit tests and the regression suite across .NET, Angular and Python - AC-to-test traceability, deterministic tests, test data builders, naming, what not to test, regression tagging, flaky-test quarantine and coverage as a signal. Use when implementing or changing behaviour that needs tests, when writing a test plan, when fixing a defect (regression test), when a test is flaky, or when defining which tests must always run before merge or release.
argument-hint: <FEAT-### or DEF-###>
---

# Automated Testing (unit and regression)

## Purpose

Make every accepted behaviour provable by fast, deterministic, automated tests and keep it proven forever through a regression suite. This skill consolidates unit-testing and regression-testing practice. Integration and browser tests are covered by `integration-testing` and `end-to-end-testing`.

## When to use

- Implementing a story: `dotnet-developer`, `angular-developer`, `python-developer`, `database-engineer`, `iot-engineer`.
- Writing `docs/quality/test-plans/FEAT-###.md` or the test strategy (`qa-engineer`).
- Fixing a defect (every fix gets a regression test) — see `defect-resolution`.
- Investigating a flaky or skipped test.
- Do not use for: host/database/broker wiring tests (`integration-testing`), browser journeys (`end-to-end-testing`), load/latency (`performance-review`).

## Prerequisites

- Acceptance criteria with IDs (`US-###-AC<n>`) and business rules (`BR-###`).
- The repository's test frameworks: inspect test projects, `package.json`, `pyproject.toml`. Use what the repo uses (xUnit or NUnit; FluentAssertions or built-in asserts; the Angular runner configured in the workspace; pytest). Do not introduce a second framework; adding one requires `dependency-management`.
- Versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md).

## Procedure

1. **Assess risk.** For each AC/BR rate impact × likelihood of defect. High-risk logic (booking conflicts, occupancy state machines, ghost-booking rules, scoring) gets exhaustive unit tests incl. boundaries.
2. **Choose the level** (test pyramid): pure logic → unit; persistence, HTTP, MQTT, SignalR wiring → integration; critical user journey → one E2E. Push each check to the lowest level that can prove it.
3. **Build the traceability table** in the test plan: `AC ID | test name(s) | level | status`. Every AC has at least one automated test or a documented reason (`NOT_APPLICABLE` / manual with owner).
4. **Write tests first or alongside** the change; confirm each new test fails without the production change (run it against the old code or temporarily revert the line).
5. **Apply stack rules:**
   - .NET: one test class per unit under test; inject `TimeProvider` (use a fake time provider in tests), never `DateTime.Now`; no real I/O in unit tests.
   - Angular: test components through their public template/inputs/outputs; use `HttpTestingController` or service fakes; avoid testing private methods.
   - Python: pytest fixtures, `freezegun`-style or injected clocks per repo, `random.Random(seed)` for simulator randomness.
6. **Keep tests deterministic:** fixed clocks, seeded randomness, no `sleep`/`Task.Delay` waits (await the condition or advance fake time), no order dependence, no shared mutable static state, culture/timezone explicit.
7. **Use test data builders** (`ARoom().WithCapacity(8).Build()`) with valid defaults; override only what the test is about.
8. **Name tests by behaviour:** `Method_Condition_ExpectedResult` or `should <result> when <condition>`; one logical assertion concept per test.
9. **Skip what has no value:** framework behaviour, auto-properties, constants, DI registration trivia, private methods, generated code.
10. **Maintain the regression suite:** tag tests guarding `ACCEPTED` critical workflows (`[Trait("Category","Regression")]` / `@pytest.mark.regression` / describe tag per repo). The suite always runs in CI and in `release-validation`. Every fixed `DEF-###` adds a regression test named or tagged with the defect ID.
11. **Handle flakiness:** reproduce with repeated runs; fix the root cause. Quarantine only with a recorded `DEF-###`, owner and due iteration; quarantined tests still run and report separately. Never silently skip or delete.
12. **Read coverage as a signal:** look for untested high-risk branches; do not write assertion-free tests to raise a percentage.
13. **Run the full relevant suite** and record actual command and result in the completion report.

## Engineering checklist

- [ ] Every AC in scope maps to ≥1 automated test in the traceability table.
- [ ] Each new test was observed failing without the change.
- [ ] No real clock, unseeded randomness, sleeps or network in unit tests.
- [ ] Every test contains a meaningful assertion.
- [ ] No new skipped/disabled test without `DEF-###` and owner.
- [ ] Regression tag applied to tests for critical accepted workflows and fixed defects.
- [ ] Test command and actual result (counts, exit code) recorded.

## Common mistakes

- Asserting on mocks only (`Verify(...)`) while ignoring outcomes → assert observable state/output.
- Over-mocking the unit under test's collaborators so the test mirrors the implementation → mock only boundaries (I/O, time, broker).
- `Thread.Sleep(500)` to wait for async work → await the task/condition or advance fake time.
- One giant test per AC → one behaviour per test, clear Arrange/Act/Assert.
- "Temporarily" skipping a failing test to get green → forbidden; fix it or quarantine with `DEF-###`.
- Tests depending on execution order or leftover data → isolate fixtures per test.
- Chasing 100% coverage with trivial tests → spend effort on high-risk logic.

## Output contract

- Test code in the repository's existing test projects/folders.
- Traceability table in `docs/quality/test-plans/FEAT-###.md` (written by `qa-engineer`, using [test-plan.md](../../../docs/templates/test-plan.md)); developers supply AC→test mapping in their completion report ([completion-report.md](../../../docs/templates/completion-report.md)).
- Check results reported as `PASSED` | `FAILED` | `NOT_RUN` | `NOT_APPLICABLE` | `BLOCKED`; quarantines recorded as `DEF-###` ([defect-report.md](../../../docs/templates/defect-report.md)).

## Verification

- Run the repo test commands (e.g. `dotnet test`, the Angular test script in `package.json` in CI mode, `pytest -q`) and the regression filter (e.g. `dotnet test --filter Category=Regression`, `pytest -m regression`).
- Run new/changed tests repeatedly (e.g. 10×) to detect flakiness before reporting `READY_FOR_REVIEW`.
- `code-reviewer` checks that tests fail without the change and contain assertions.

## References

- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gates C and E
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
- https://learn.microsoft.com/dotnet/core/testing/
- https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview
- https://angular.dev/guide/testing
- https://docs.pytest.org/
