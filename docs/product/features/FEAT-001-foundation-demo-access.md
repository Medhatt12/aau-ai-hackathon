# FEAT-001 — Executable foundation & demo access

| Field | Value |
|---|---|
| Epic | `EPIC-001` |
| Status | PARTIALLY ACCEPTED (Gate G, ITER-00, 2026-11-28) — US-002 ACCEPTED (PO; human sign-off pending); US-001 BLOCKED on AC4 (CI never run) + `.env.example`. See [acceptance record](#acceptance-record--iter-00-gate-g-2026-11-28) |
| Priority | Rank 1 / MUST — unblocks every other feature; retires environment risk (RISK-001, RISK-002) |
| Owner | product-owner |
| Version | 2 (2026-11-27) — see [change log](#change-log) |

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
| Status | BLOCKED (Gate G 2026-11-28) — AC1–AC3, AC6 met; AC4 NOT_RUN; AC5 condition `.env.example` |

- `US-001-AC1` — Given a clean clone, the prerequisites from the engineering baseline and a `.env` created from `.env.example`, When the single documented start command is run, Then frontend, backend, database, MQTT broker and simulator report healthy within 90 s (container images already present).
- `US-001-AC2` (v2) — Given the stack is running, When `GET /health/ready` is requested, Then it responds 200 with `status` = `Healthy` and `checks.sqlite` = `Healthy` and `checks.mqtt` = `Healthy`; When the broker container is stopped, Then within 30 s `/health/ready` responds 503 with `status` = `Unhealthy` and `checks.mqtt` = `Unhealthy` (`/health/live` may stay 200).
- `US-001-AC3` (v2) — Given the simulator publishes a heartbeat at least every 10 s, When Felix (FacilityManager) calls `GET /api/v1/devices` twice ≥ 15 s apart, Then each of the 6 simulated devices (`sim-<room>-01`, per [seed-data.md](../../architecture/seed-data.md)) is listed with `evidenceClass` = `SIMULATED` and a `lastSeenUtc` no older than 15 s at each call, and the value has advanced between the calls. *(Minimum evidence = API response; a UI page is not required in ITER-00.)*
- `US-001-AC4` — Given a push to the repository, When CI runs, Then build and the automated smoke test run and the pipeline fails if either fails.
- `US-001-AC5` — Given the repository, When it is scanned for credentials, Then none are committed; all secrets come from environment variables with placeholders in `.env.example`.
- `US-001-AC6` (v2) — Given the running stack, When its configuration and logs are inspected, Then (a) application services write logs only to stdout/stderr (no log files or log tables persisted by the app), (b) every service in the compose file has a bounded container log configuration (size/count rotation), and the README states that logs are removed with the containers and the demo stack is recreated at least every 7 days, and (c) after the sign-in + heartbeat demo flow, the collected container logs contain no seeded user names, e-mail addresses, passwords, session cookies or booking titles — only pseudonymous user IDs (BR-032).

**Business rules:** BR-018, BR-032. **Non-functional:** startup ≤ 90 s (D-03). **Notes:** container runtime per [ADR-0002](../../architecture/decisions/ADR-0002-podman-container-runtime.md). Health semantics per [guidelines.md](../../architecture/guidelines.md) §Health. AC6 is a pragmatic hackathon interpretation of "≤ 7 days": time-based deletion is not natively offered by the Podman log driver, so retention is bounded by container lifetime + size rotation.

### US-002 — Demo sign-in with seeded users and roles
**As** Emma or Felix **I want** to sign in as a seeded demo user **so that** I see and can do only what my role allows.

| Field | Value |
|---|---|
| Feature | `FEAT-001` |
| Priority | MUST, Tier 0 |
| Size / estimate | S / 2 h |
| Type | user story |
| Status | ACCEPTED by PO (Gate G 2026-11-28) — critical mode: **human sign-off pending** |

- `US-002-AC1` (v2) — Given seeded users "Emma" (Employee), "Ben" (Employee) and "Felix" (FacilityManager) with credentials supplied via environment configuration, When Emma signs in with valid credentials, Then within 2 s she reaches the room overview and sees her name and role in the app shell. In ITER-00 the room overview is a **read-only list** of all seeded rooms — 7 per [seed-data.md](../../architecture/seed-data.md), incl. Atlas without sensor — (name, capacity, equipment) loaded from `GET /api/v1/rooms`; search, availability and booking are US-003/US-004.
- `US-002-AC2` — Given wrong credentials, When sign-in is attempted, Then the message "Invalid sign-in" is shown without revealing which field was wrong, and no session is created.
- `US-002-AC3` — Given no session, When any API other than health and sign-in is called, Then it responds 401 and the UI shows the sign-in page.
- `US-002-AC4` (v2) — Given the FacilityManager-only endpoint `GET /api/v1/devices` (device list, precursor of US-010), When Emma (Employee) calls it, Then it responds 403 and returns no device data; When Felix calls it, Then it responds 200 (BR-002). *(The booking variant — Employee cancelling another user's booking → 403, nothing changes — is re-verified once bookings exist, from ITER-01.)*
- `US-002-AC5` — Given Emma is signed in, When she signs out, Then subsequent API calls with the old session respond 401.

**Business rules:** BR-001, BR-002. **Non-functional:** no passwords or session tokens in logs. **Notes:** DEC-004 (accepted); auth per [ADR-0007](../../architecture/decisions/ADR-0007-demo-authentication.md); UX: [sign-in and app shell](../../ux/specs/sign-in-and-app-shell.md) (in progress), devices route per [admin-device-health spec](../../ux/specs/admin-device-health-and-simulation.md) (UI not required in ITER-00).

## Dependencies
- Architecture: [overview](../../architecture/overview.md), [guidelines](../../architecture/guidelines.md), ADR-0002…0009 — available.
- REST: `GET /api/v1/rooms` (R1) and `GET /api/v1/devices` (D1, FacilityManager) in [rest-api-v1](../../architecture/contracts/rest-api-v1.md); seed data per [seed-data.md](../../architecture/seed-data.md).
- MQTT heartbeat/status: [mqtt-status-v1](../../architecture/contracts/mqtt-status-v1.md) — US-001-AC3.
- Environment: RISK-001/RISK-002 (Podman compose health polling, Node 23).

## Risks and assumptions
- `podman compose up --wait` is unreliable (RISK-001) → health must be polled.
- Seeded password sign-in is accepted for the demo (DEC-004).

## Definition of Ready check
- [x] Objective and value clear
- [x] Measurable AC for every story
- [x] Scope and out-of-scope defined
- [x] Dependencies identified
- [x] UX input available or not needed — [design system](../../ux/design-system.md), [interaction patterns](../../ux/interaction-patterns.md); sign-in/shell spec in progress (`docs/ux/specs/sign-in-and-app-shell.md`) — must exist before ITER-00-T03 review (T07)
- [x] Architecture input available or not needed — ADR-0002…0009, overview, guidelines, contracts incl. D1, seed-data
- [x] Environment/hardware limitations documented (simulator only)
- [x] Sliceable into increments (US-001 then US-002)

**Verdict:** READY (Gate A) for ITER-00. Value check: highest-value next increment — every MUST story depends on it and it retires RISK-001/002.

## Acceptance record — ITER-00 Gate G (2026-11-28)
Evaluated against FEAT-001 v2.1 (AC unchanged; no AC redefined to fit the implementation).

**Evidence:** [QA report](../../quality/ITER-00-qa-report.md) (§1–10, §11 c3, §12 c4 — Playwright 13/13, API checks 20/20, axe 0 violations, screenshots in `docs/quality/evidence/ITER-00/`) · [integration report](../../integration/ITER-00-integration-report.md) (INTEGRATED) · reviews in `docs/delivery/reports/`: REV-FEAT-001-c1/c2 APPROVED, SEC-FEAT-001-c2 APPROVED (supersedes c1 CHANGES_REQUIRED), UXR-FEAT-001-c2 APPROVED (supersedes c1 CHANGES_REQUIRED). No open BLOCKER/CRITICAL findings; open findings are Low/minor only.

| AC | QA result | PO evaluation |
|---|---|---|
| US-001-AC1 | PASS — 58.8 s warm (integration 44–58 s); 95.9 s with backend image rebuild (DEF-001, Low) | Met. Precondition "images already present" holds in the warm case; rebuild time is outside the AC. D-03 met. |
| US-001-AC2 | PASS — 503 `Unhealthy` 1.2–1.3 s after broker stop; recovery 2.9 s | Met |
| US-001-AC3 | PASS — 6/6 `SIMULATED`, max age ≤ 2.9 s, advancing (API + UI) | Met (SIMULATED) |
| US-001-AC4 | **NOT_RUN** — `.github/workflows/ci.yml` exists/parses (no `continue-on-error` on gates), never executed | **Not met — no execution evidence.** Static presence is not acceptance evidence for an executable enabler. |
| US-001-AC5 | PASS — 0 secret hits in 195 files; caveat OBS-02: `.env.example` not in repo | **Conditionally met** — AC text requires placeholders in `.env.example`; file must be created and committed by the human (agents blocked by content policy). |
| US-001-AC6 | PASS (a)(b)(c) — stdout only, bounded json-file logs, 0 PII/secret hits | Met |
| US-002-AC1 | PASS — rooms reached in 334–862 ms; "Emma · Employee"; 7 rooms | Met |
| US-002-AC2 | PASS — "Invalid sign-in", no cookie, `/auth/me` 401 | Met |
| US-002-AC3 | PASS — 401 on rooms/devices/me; deep link → sign-in | Met |
| US-002-AC4 | PASS — Emma 403 no device data; Felix 200 (6); UI "Not permitted" | Met (booking variant deferred to ITER-01 per v2) |
| US-002-AC5 | PASS — old session 401 after sign-out | Met |
| US-007-AC1 | PASS — heartbeat 5 s, 6 devices, lastSeen advancing | Met (SIMULATED) |
| US-007-AC2 | PASS — contract validator 0 failures, 0 ingress rejections, `evidenceClass`=`SIMULATED` | Met (SIMULATED) |

**Verdicts**
| Story | Verdict | Condition to close |
|---|---|---|
| US-001 | **BLOCKED** | (1) Human authorises a push; first CI run on GitHub is green for all jobs incl. smoke (run URL recorded in QA report). (2) Human creates and commits `.env.example` with placeholders (content provided by agents); QA/security confirm placeholders only. Then PO re-accepts without re-running other ACs unless code changed. |
| US-002 | **ACCEPTED (PO)** — critical mode, **human sign-off required** | Human confirms the demo sign-in/role behaviour (Emma 403 / Felix 200, sign-out) using the QA evidence or a live run. Not dependent on CI first run (behaviour fully verified on the running stack). |
| US-007 AC1–AC2 | **ACCEPTED** (SIMULATED) | AC3–AC4 remain NOT_STARTED (ITER-02). |

**Known limitations accepted for ITER-00 (not blocking):** DEF-001 start with backend rebuild ~90–96 s; OBS-05 sessions lost when backend container is recreated (users must sign in again); CR-06(b) MQTT adapter state transitions only covered by live broker-stop test; UX-SH-11/18 live outage UI verified in unit tests only.

**Carry-over into ITER-01 backlog:** see [backlog.md § ITER-00 carry-over](../backlog.md#iter-00-carry-over-into-iter-01).

## Change log
| Date | Version | Change | Reason |
|---|---|---|---|
| 2026-11-27 | 2 | US-001-AC2, AC3, AC6 and US-002-AC1, AC4 made testable in ITER-00 (health endpoint semantics; device list as observable evidence; log retention interpretation; room overview = read-only list; FM-only example = device list). Statuses → READY. | ITER-00-PO1 Gate A: bookings and device UI do not exist in ITER-00. No intent change; booking-based 403 moves to ITER-01. |
| 2026-11-27 | 2.1 | Aligned to architecture: AC2 health JSON (`checks.sqlite`/`checks.mqtt`, 503 `Unhealthy`, no Degraded); AC3 field `evidenceClass`, 6 named simulated devices; US-002-AC1 lists all 7 seeded rooms. | ITER-00-PO1-c1: D1 endpoint and seed-data.md published by architect. |
| 2026-11-28 | 2.1 (status only) | Gate G acceptance record added; US-002 ACCEPTED (PO, human sign-off pending); US-001 BLOCKED (AC4 NOT_RUN, `.env.example` missing). No AC text changed. | ITER-00 Gate G. |
