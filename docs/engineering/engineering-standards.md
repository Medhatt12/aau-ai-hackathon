# Engineering Standards

Cross-cutting standards shared by all components. Technology conventions are in [.github/instructions/](../../.github/instructions/); procedures are in [.github/skills/](../../.github/skills/). The architect maintains this file; changes to governance require human approval.

## Architecture
- Modular monolith for the backend MVP. Each module = one bounded context with a small public API; no cross-module table access; cross-module reactions via in-process events or explicit calls to public APIs.
- Dependency direction: API/hosting → application → domain. Domain has no framework or infrastructure dependencies beyond what the architect approves.
- Module boundaries are enforced deterministically (project references and/or architecture tests) from Iteration 0.
- Contracts between components (REST, SignalR, MQTT) are versioned documents in `docs/architecture/contracts/`, with machine-readable schemas where practical, and are validated in tests on both sides.

## Correctness and reliability
- Inputs that can be delivered more than once (MQTT, retries, webhooks) are processed idempotently.
- Time comes from an injectable clock; timestamps are UTC.
- Sensor data has freshness: stale or missing → `unknown`.
- State machines (e.g. booking lifecycle) are explicit and tested for every transition, including invalid ones.

## Security and privacy (baseline)
- Authentication for users and devices; authorization on every endpoint/hub method/topic; organization isolation in every query.
- Secrets only via environment/secret stores; `.env.example` documents variables.
- No raw audio/video leaves devices; no facial recognition; telemetry retention defined.
- Dependency vulnerability scanning in CI.

## Observability
- Structured logging with correlation IDs (HTTP request, device command).
- Health endpoints for every service (`/health/live`, `/health/ready` or equivalent).
- Metrics added when a performance budget or SLO exists — not speculatively.

## Testing
- Each AC → at least one automated test (or documented manual verification with reason).
- Regression suite = tests for all accepted critical workflows; runs at every integration checkpoint and in CI.
- Deterministic tests only; flaky tests are defects.

## Dependencies
- Each new dependency is justified (need, alternatives, maintenance, license, security) per the `dependency-management` skill. Lockfiles are committed.

## Documentation
- Decisions as ADRs; contracts as versioned docs; delivery state in `docs/delivery/`. Diagrams in Mermaid.
