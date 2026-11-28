# UX Review — UXR-FEAT-001-c1

| Field | Value |
|---|---|
| Reviewer | ux-designer (independent) |
| Date | 2026-11-28 |
| Basis | [sign-in-and-app-shell.md](../../ux/specs/sign-in-and-app-shell.md) v1, design-system v1.1, accessibility.md; QA screenshots + axe results in `docs/quality/evidence/ITER-00/`; code `src/frontend/src/app/**` |
| Verdict | **CHANGES_REQUIRED** (1 MAJOR) |

## Acceptance checks
| ID | Result |
|---|---|
| UX-SH-01, 02, 05, 07, 08, 09, 10, 15 | PASS (02 subject to UX-01) |
| UX-SH-03, 04, 06, 14 | PASS (code + unit tests; not captured live) |
| UX-SH-11 | PARTIAL — code PASS; live outage while UI open NOT_VERIFIABLE |
| UX-SH-12 | PARTIAL — 360 px PASS with UX-02; 320 px NOT_VERIFIABLE |
| UX-SH-13 | PARTIAL — axe 0 violations on 4 pages; error state not scanned; keyboard-only run not recorded |

## Findings
| ID | Severity | Location | Issue | Disposition |
|---|---|---|---|---|
| UX-01 | MAJOR | `sign-in-page.ts` ErrorSummary | `aria-labelledby` on role-less `div` → reason ("Invalid sign-in") may not be announced | c3 fix + axe scan of error state |
| UX-02 | MINOR | `app-shell.ts` < sm | header 3 rows, "Sign out" wraps; may hide focused element (2.4.11) | c3 |
| UX-03 | MINOR | connection banner | focus falls to body when banner removed | c3 |
| UX-04 | MINOR | `page-alert.ts` | `role="alert"` on background errors → double urgent announcements | c3 |
| UX-05 | MINOR (spec origin) | password toggle | accessible name "Show password" while visible text says "Hide" (2.5.3) | c3 + spec v1.1 |
| UX-06 | INFO | `h1[appPageHeading]` | full-width focus ring | c3 (`w-fit`) |
| UX-07 | INFO | `sign-in-error-*.png` | screenshot taken before focus moved | QA retake in re-verification |

Spec changes: room count example 6 → 7; CR-01 generic copy confirmed for 403/415/other 4xx/5xx; v1.1 for UX-01…UX-05.
