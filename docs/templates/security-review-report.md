# Security Review — SEC-FEAT-###-c#

| Field | Value |
|---|---|
| Reviewer | security-engineer |
| Scope | diff / components / boundaries |
| Threat model version | link |
| Verdict | APPROVED / CHANGES_REQUIRED / BLOCKED |

## Checks executed
| Check | Command / method | Result |
|---|---|---|
| Dependency scan (.NET) | `dotnet list package --vulnerable --include-transitive` | |
| Dependency scan (npm) | `npm audit` | |
| Dependency scan (Python) | `pip-audit` | |

## Findings
| ID | Severity | Category (OWASP/API/IoT/privacy) | Location | Description | Evidence | Impact / exploitability | Recommendation |
|---|---|---|---|---|---|---|---|
| SEC-FEAT-###-c#-F01 | | | `file:line` | | | | |

## Privacy assessment
- Personal data processed:
- Raw audio/video leaves device? (must be "no")
- Retention:

## Escalations
<Verified CRITICAL/BLOCKER items escalated to human.>
