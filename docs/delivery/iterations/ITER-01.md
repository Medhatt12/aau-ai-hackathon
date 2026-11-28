# ITER-01 — First booking workflow

| Field | Value |
|---|---|
| Time box | ~20 developer-hours app track + conditional 3–5 h Live Lab spike (HUMAN-T01) — calendar dates pending DEC-001 |
| Profile | hackathon |
| Status | NOT_STARTED (approved by human 2026-11-27) |

## Goal (demo sentence)
"Emma finds a free room and books it; Ben's conflicting booking — even ten at once — is rejected; Emma sees and cancels her bookings."

## Committed scope
| Story | Value rationale | Size | Mode | Evidence class |
|---|---|---|---|---|
| US-003 Find available rooms (AC1–AC6) | Core user value | S | standard | N/A |
| US-004 Book a room (AC1–AC9) | Core user value | M | standard | N/A |
| US-005 Prevent conflicting bookings incl. concurrent (AC1–AC4) | Data integrity (critical area) | S | **critical** (DB integrity, ADR-0004) | N/A |
| US-006 View and cancel my bookings (AC1–AC4; AC5 retention job may slip to ITER-02) | Completes booking lifecycle | S | standard | N/A |

## Parallel hardware track (not a user feature)
| Task | Outcome |
|---|---|
| ITER-01-HW1 (embedded-engineer) | **Conditional on HUMAN-T01 (Live Lab slot) — not relied upon.** Level A only (DEC-015): vendor radar presence example verified remotely, HW-REMOTE capability evidence, 3–5 h. No slot → swap rule, demo fully SIMULATED. See [hardware-strategy.md](../../hardware/hardware-strategy.md). |

## Stretch
- US-012 Manual check-in (API + button) if all committed stories are VERIFIED.

## Tasks
| Task | Description | Agent | Allow-list | Depends on | Est. h | Status |
|---|---|---|---|---|---|---|
| ITER-01-T01 | UX spec confirmation for discovery/booking/my-bookings (rename to FEAT-002 spec) | ux-designer | `docs/ux/**` | — | 0.5 | NOT_STARTED |
| ITER-01-T02 | Rooms availability query + Bookings module (slot-claim table, create/cancel/list, BR-003..BR-010, REST per `rest:spacepulse-api@v1`), concurrency test US-005-AC3 | dotnet-developer | `src/backend/**` | ITER-00 DONE | 8 | NOT_STARTED |
| ITER-01-T03 | Room discovery, booking form/time-slot picker, my bookings + cancel; all states | angular-developer | `src/frontend/**` | T01; REST contract | 6 | NOT_STARTED |
| ITER-01-T04 | Reviews: code; security (IDOR on bookings — TM-04); UX | code-reviewer, security-engineer, ux-designer | read-only | T02, T03 | 2 | NOT_STARTED |
| ITER-01-T05 | QA: AC verification + browser E2E booking journey + concurrency evidence | qa-engineer | `tests/e2e/**`, `docs/quality/**` | T04 | 2.5 | NOT_STARTED |
| ITER-01-T06 | Integration + regression (ITER-00 smoke) | integration-engineer | `docs/integration/**` | T05 | 1 | NOT_STARTED |
| ITER-01-HW1 | Live Lab Level A spike (conditional) | embedded-engineer | `docs/hardware/**` | HUMAN-T01 slot | 3–5 | NOT_STARTED |

## Gate plan
| Story | A | B | C | D | E | F | G |
|---|---|---|---|---|---|---|---|
| US-003..006 | PO spec ✔ | REST v1 + ADR-0004 | build/tests | code + security + UX | QA + E2E | INT | PO |
| US-005 | ✔ | ADR-0004 (critical) | concurrency test | + security | negative cases | INT | PO + human sign-off |

## Regression scope
ITER-00: stack starts healthy, sign-in/out, 401/403, simulator heartbeat.

## Risks and fallbacks
| Risk | Fallback |
|---|---|
| SQLite "database busy" under concurrent writes | WAL + busy timeout + short immediate transactions (ADR-0004); concurrency test is the gate |
| Board/toolchain not available | Hardware go/no-go = no-go → swap rule, demo fully SIMULATED (DEC-002) |

## Demo plan
Emma searches a slot → books Vega → Ben tries overlapping slot → "Room already booked" → run concurrency test live (1×201, 9×409) → Emma cancels → slot free again.


