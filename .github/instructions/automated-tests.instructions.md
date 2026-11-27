---
name: 'Automated tests'
description: 'Conventions for unit, integration, E2E and simulation tests in all languages.'
applyTo: '**/*Tests/**, **/*.Tests/**, **/tests/**, **/test/**, **/e2e/**, **/*.spec.ts, **/*.test.ts, **/test_*.py, **/*_test.py, **/*Tests.cs, **/playwright.config.*'
---
# Automated test conventions

Procedures: `automated-testing`, `integration-testing`, `end-to-end-testing` skills.

**Purpose and traceability**
- Each test verifies behavior a user, API consumer or device relies on. Reference the AC or defect it covers in the test name or a trait/tag (e.g. `US-031-AC2`, `DEF-009`).
- A test must fail without the behavior it verifies. No assertion-free tests.

**Naming**
- .NET: `Method_or_Scenario_ExpectedResult` or `Given_When_Then` style, consistent per project. TypeScript: `describe('<unit>')` + `it('should …')`. Python: `test_<behavior>`.

**Determinism**
- No real time (`TimeProvider`/fake timers/`freezegun`-style control), no unseeded randomness, no sleeps — wait on conditions with timeouts.
- Tests are independent and can run in any order and in parallel; each creates and cleans up its own data.
- Real external services are replaced only at true system boundaries; for integration tests prefer real SQLite and a real local broker when available.

**Structure**
- Arrange–Act–Assert; one behavior per test; builders/factories for test data; no logic-heavy test helpers that need their own tests.

**Forbidden**
- Disabling, skipping or deleting failing tests to make a pipeline pass. A quarantined flaky test needs a `DEF-###`, an owner and a deadline.
- Changing production behavior to satisfy a test written by QA without a product/architecture decision.
- Asserting on log text or private implementation details unless that is the contract.

**Evidence**
- Report the exact command and the summary line (passed/failed/skipped counts). Unexecuted suites are reported `NOT_RUN` with a reason.
- Hardware-dependent tests declare their evidence class (`HW-PHYSICAL`, `HW-REMOTE`, `SIMULATED`).

**E2E**
- Role/label-based locators or stable `data-testid`; seeded data; traces/screenshots retained on failure.
