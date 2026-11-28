# UX Review — UXR-FEAT-001-c2

| Field | Value |
|---|---|
| Reviewer | ux-designer (independent) |
| Date | 2026-11-28 |
| Basis | spec [sign-in-and-app-shell.md](../../ux/specs/sign-in-and-app-shell.md) v1.1; QA report §11–12; evidence incl. `*-320.png`, `axe-sign-in-error.json`, `axe-sign-in-empty-submit.json` |
| Previous | [UXR-FEAT-001-c1](UXR-FEAT-001-c1.md) |
| Verdict | **APPROVED** |

## Findings status
| ID | Status |
|---|---|
| UX-01 (MAJOR) | RESOLVED — `role="group"` + dynamic `aria-describedby`; axe error state 0 violations |
| UX-02 | RESOLVED — header 2 rows at 320/360; scroll-padding tracks header height; no horizontal scroll (QA c4) |
| UX-03 | RESOLVED (code + unit test) |
| UX-04, UX-05, UX-06, UX-07 | RESOLVED |

## Acceptance checks
PASS: UX-SH-01…10, 12…17. PARTIAL (code + unit tests only): UX-SH-11 (live API outage with UI open), UX-SH-18 (Retry-now focus hand-off live). NOT_RUN: focus ring after keyboard submit (OBS-07).

## New findings
| ID | Severity | Issue | Disposition |
|---|---|---|---|
| UX-08 | MINOR | Role truncated "Facility mana…" at 360 px | ITER-01 (angular-developer) |
| UX-09 | INFO | Spec should document compact pill (< 359 px) | spec v1.2 (ux-designer, approved) |
| UX-10 | INFO | Skip link after route change — accepted as intended | none |
