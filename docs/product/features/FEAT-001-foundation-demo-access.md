# FEAT-001 — Executable foundation & demo access

| Field | Value |
|---|---|
| Epic | `EPIC-001` |
| Status | NOT_STARTED |
| Priority | Rank 1 / MUST — unblocks every other feature; retires environment risk (RISK-001, RISK-002) |
| Owner | product-owner |
| Version | 1 (2026-11-27) |

## Business objective
Every iteration must end in a demonstrable increment. Without a one-command, healthy stack and authenticated users there is nothing to demonstrate and no way to enforce role rules. US-001 is a **technical enabler** (executable verification required, not reported as a user feature); US-002 delivers user-observable sign-in.

## Target users
Delivery team and demo operator (US-001); Emma and Felix ([personas.md](../personas.md)) (US-002).

## Success metrics
| Metric | Baseline | Target | How measured |
|---|---|---|---|
| D-03 Startup time | n/a | ≤ 90 s with images present | Startup log |
| CI smoke result | n/a | Green on every push to the main branch | CI run |

## Scope
- **MVP (in scope):** one start command for all services; health checks; simulator heartbeat visible to the backend; CI build + smoke test; seeded users (≥ 2 Employees, 1 FacilityManager) and ≥ 6 seeded rooms; sign-in/sign-out; backend authorization by role.
- **Out of scope:** SSO, registration, password reset, multi-tenancy (BR-001), user administration UI.
- **Simulated vs physical:** heartbeat comes from the simulator and is labelled `SIMULATED`.

## Business rules
| ID | Rule |
|---|---|
| `BR-001` | Single organization ([business-rules.md](../business-rules.md)) |
| `BR-002` | Roles Employee / FacilityManager, backend-enforced |
| `BR-018` | Evidence labelling |

## User stories

### US-001 — Executable walking skeleton (technical enabler)
**As** the delivery team **we want** the full stack to start with one command and report healthy **so that** every iteration can be demonstrated and tested end to end.

| Field | Value |
|---|---|
| Feature | `FEAT-001` |
| Priority | MUST, Tier 0 |
| Size / estimate | M / 7 h |
| Type | technical enabler (executable verification required) |
| Status | NOT_STARTED |

- `US-001-AC1` — Given a clean clone, the prerequisites from the engineering baseline and a `.env` created from `.env.example`, When the single documented start command is run, Then frontend, backend, database, MQTT broker and simulator report healthy within 90 s (container images already present).
- `US-001-AC2` — Given the stack is running, When the backend health endpoint is requested, Then it reports healthy including database and broker connectivity; When the broker is stopped, Then health reports degraded within 30 s.
- `US-001-AC3` — Given the simulator publishes a heartbeat at least every 10 s, When the backend receives it, Then the simulated device's last-seen time is updated within 15 s and the device is marked `SIMULATED`.
- `US-001-AC4` — Given a push to the repository, When CI runs, Then build and the automated smoke test run and the pipeline fails if either fails.
- `US-001-AC5` — Given the repository, When it is scanned for credentials, Then none are committed; all secrets come from environment variables with placeholders in `.env.example`.
- `US-001-AC6` — Given application logs, When inspected, Then entries older than 7 days are not retained and no entry contains names, credentials or booking titles (BR-032).

**Business rules:** BR-018, BR-032. **Non-functional:** startup ≤ 90 s (D-03). **Notes:** container runtime per [ADR-0002](../../architecture/decisions/ADR-0002-podman-container-runtime.md).

### US-002 — Demo sign-in with seeded users and roles
**As** Emma or Felix **I want** to sign in as a seeded demo user **so that** I see and can do only what my role allows.

| Field | Value |
|---|---|
| Feature | `FEAT-001` |
| Priority | MUST, Tier 0 |
| Size / estimate | S / 2 h |
| Type | user story |
| Status | NOT_STARTED |

- `US-002-AC1` — Given seeded users "Emma" (Employee), "Ben" (Employee) and "Felix" (FacilityManager) with credentials supplied via environment configuration, When Emma signs in with valid credentials, Then she reaches the room overview within 2 s and sees her name and role.
- `US-002-AC2` — Given wrong credentials, When sign-in is attempted, Then the message "Invalid sign-in" is shown without revealing which field was wrong, and no session is created.
- `US-002-AC3` — Given no session, When any API other than health and sign-in is called, Then it responds 401 and the UI shows the sign-in page.
- `US-002-AC4` — Given Emma (Employee), When she calls a FacilityManager-only action (e.g., cancel another user's booking), Then it responds 403 and nothing changes (BR-002).
- `US-002-AC5` — Given Emma is signed in, When she signs out, Then subsequent API calls with the old session respond 401.

**Business rules:** BR-001, BR-002. **Non-functional:** no passwords or session tokens in logs. **Notes:** proposed DEC-004.

## Dependencies
- Architecture: stack and module layout (INIT-T02), health contract.
- MQTT heartbeat topic/payload (INIT-T06) — US-001-AC3.
- Environment: RISK-001/RISK-002 (Podman compose health polling, Node 23).

## Risks and assumptions
- `podman compose up --wait` is unreliable (RISK-001) → health must be polled.
- `ASSUMPTION:` seeded password sign-in is acceptable for the demo (DEC-004 proposed).

## Definition of Ready check
- [x] Objective and value clear
- [x] Measurable AC for every story
- [x] Scope and out-of-scope defined
- [x] Dependencies identified
- [ ] UX input available or not needed — sign-in page needs minimal UX (INIT-T03 pending)
- [ ] Architecture input available or not needed — pending INIT-T02 / INIT-T06
- [x] Environment/hardware limitations documented (simulator only)
- [x] Sliceable into increments (US-001 then US-002)

**Verdict:** product-ready; READY once INIT-T02/T03/T06 outputs exist.
