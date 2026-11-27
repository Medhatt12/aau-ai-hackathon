---
name: security-review
description: Independent, read-only security review of an actual change set producing a SEC-<FEAT>-c<cycle> report - scope from the diff, OWASP Top 10 and OWASP API Security Top 10 checks, authentication and authorization including object-level and organization/tenant isolation, input validation, secrets, sensitive data in logs, IoT/MQTT authentication and ACLs, real-time hub (e.g. SignalR) group authorization, dependency vulnerability scans (dotnet, npm, pip-audit), privacy (no raw audio/video, data minimization, retention), severity-ranked findings and an APPROVED / CHANGES_REQUIRED / BLOCKED verdict. Use when a change touches authentication, authorization, input handling, secrets, device or broker communication, personal or sensor data, dependencies, or when the security gate must be evaluated for a feature or release.
argument-hint: <FEAT-###> [base-ref] [cycle]
---

# Security Review

## Purpose

Give an independent, evidence-based judgement on whether a change introduces exploitable weaknesses or privacy violations, before it reaches QA and users. The reviewer reads the actual diff and runs scanners; findings go back to the owning developer. The reviewer never edits production code.

## When to use

- A feature/defect fix is `READY_FOR_REVIEW` and touches security-relevant code (primary agent: `security-engineer`; `code-reviewer` hands off).
- Dependency manifests changed; a new external integration, device type or data type is added.
- Release or gate evaluation per [quality-gates.md](../../../docs/engineering/quality-gates.md).
- Do not use for: architecture-level threat analysis (use `threat-modeling`), general code quality (use `code-review`), fixing the findings (owning developer, e.g. via `defect-resolution`).

## Prerequisites

- Work assignment, completion report, base/head refs, linked ACs, ADRs, contracts.
- Current `docs/security/threat-model.md`; if missing or outdated for the changed boundary, record a finding and recommend `threat-modeling`.
- Ability to run build and scanner commands for the repository's stacks.
- If evidence is missing (cannot build, no access to config): record it, continue with static review, use `BLOCKED` only if a verdict is impossible.

## Procedure

1. **Scope from the diff.** `git --no-pager diff --stat <base>...HEAD` and full diff; record SHAs. Classify changed files: endpoints, auth, data access, message handlers (MQTT/SignalR), config/secrets, dependencies, firmware, infrastructure.
2. **Map to threats.** For each changed trust boundary, look up the threat model entries and their required mitigations; verify each mitigation in code.
3. **AuthN/AuthZ.** Every endpoint/hub method has explicit authorization (no reliance on UI hiding). Check object-level authorization (BOLA): resource IDs from the request are checked against the caller's organization/tenant and role in the query itself. Check function-level authorization for admin operations. Verify tenant filters cannot be bypassed (global query filters, raw SQL).
4. **Real-time hubs (e.g. SignalR).** Connection requires authentication; joining a group (room/org) is authorized server-side; clients cannot choose arbitrary group names; broadcasts cannot leak other tenants' data.
5. **Input validation and injection.** Validate type, length, range, format at boundaries; parameterized queries only; output encoding in UI; no deserialization of untrusted types; file/path inputs canonicalized; mass assignment prevented (explicit DTOs).
6. **IoT/MQTT.** Broker: no anonymous in non-dev, per-device credentials and ACL, TLS on non-local listeners. Backend ingress: topic `deviceId` matches payload and authenticated identity, schema + size validation, rate/volume limits, malformed messages cannot crash consumers. Commands: authorized user → command mapping, expiry, no safety-relevant actuation.
7. **Secrets.** No secrets in code, config committed to git, logs, or client bundles; search the diff (`git --no-pager diff <base>...HEAD | Select-String -Pattern "password|secret|apikey|token|connectionstring" `) and any secret scanner configured in the repo. Dev defaults clearly separated.
8. **Logging and errors.** No tokens, passwords, personal data or raw sensor payloads with personal content in logs; errors return problem details without stack traces in non-dev; security events (auth failures, ACL denials) are logged.
9. **Privacy.** Verify data minimization: no raw audio/video/images transmitted or stored; only derived classes/features with confidence; no facial recognition or person identification; retention periods implemented; personal data (bookings, user IDs) access-controlled.
10. **Dependencies.** Run the scanners for each changed stack and record actual output: `dotnet list package --vulnerable --include-transitive`, `npm audit --omit=dev` (and full `npm audit`), `pip-audit -r requirements.txt` (or project equivalent). Each HIGH/CRITICAL advisory reachable in the product becomes a finding.
11. **OWASP sweep.** Walk the OWASP Top 10 and OWASP API Security Top 10 categories against the diff; note "checked, no finding" per category in the report.
12. **Write findings** (format below), decide verdict: any open `BLOCKER`/`CRITICAL`/`MAJOR` → `CHANGES_REQUIRED`; cannot judge → `BLOCKED`; else `APPROVED` with `MINOR` deferrals listed.
13. **Escalate** verified `CRITICAL`/`BLOCKER` (and `MAJOR` with active exposure) immediately to the `orchestrator`, which escalates to the human project owner. Do not disclose exploit details outside the report.

### Finding format

ID `SEC-<FEAT>-c<cycle>-F##` · Severity (`BLOCKER`…`SUGGESTION`) · Category (OWASP/API ID or privacy/IoT) · Location `file:line` · Description · Evidence (diff excerpt, request, scanner output) · Impact/exploit scenario · Optional CVSS-like rationale (attack vector, privileges, user interaction, impact) · Recommended correction · Verification test that proves the fix.

## Engineering checklist

- [ ] Base/head SHAs recorded; full diff reviewed.
- [ ] Every endpoint/hub method/message handler in the diff has authZ incl. object-level and tenant checks.
- [ ] MQTT broker auth/ACL/TLS and ingress validation checked if touched.
- [ ] Secrets search executed; no secrets in diff.
- [ ] Logs reviewed for sensitive data.
- [ ] Privacy: no raw audio/video/images leave the device; retention implemented.
- [ ] Dependency scanners run for every changed stack; outputs attached.
- [ ] OWASP Top 10 and API Top 10 categories each marked checked.
- [ ] Each finding has ID, severity, evidence, correction, verification test.
- [ ] `git status` shows no reviewer modifications.

## Common mistakes

- Checking only that `[Authorize]` exists → verify object-level and tenant checks on the data query.
- Treating dev-only broker settings as acceptable in deployment config → check the environment-specific config.
- Reporting scanner output without triage → state reachability and severity per advisory.
- Fixing a "one-line" issue yourself → write the finding; reviewers never modify code.
- Vague findings ("validate input") → cite file:line, payload and expected rule.
- Ignoring the simulator/admin tools → they are clients with credentials; review them too.

## Output contract

- `SEC-<FEAT>-c<cycle>` using [security-review-report.md](../../../docs/templates/security-review-report.md), returned to the `orchestrator` and filed at `docs/delivery/reports/SEC-<FEAT>-c<cycle>.md`: scope, SHAs, commands and actual outputs, OWASP coverage table, findings, prior-finding status (c2+), verdict `APPROVED` | `CHANGES_REQUIRED` | `BLOCKED`.
- Threat model update requests recorded as findings (security-engineer updates `docs/security/threat-model.md` via `threat-modeling`).

## Verification

- Each finding is reproducible from SHA, location and evidence.
- No `APPROVED` report has open `BLOCKER`/`CRITICAL`/`MAJOR`.
- Scanner commands in the report re-run with the same results on the same SHA.

## References

- https://owasp.org/www-project-top-ten/
- https://owasp.org/API-Security/
- https://cheatsheetseries.owasp.org/
- https://mosquitto.org/documentation/
- https://learn.microsoft.com/aspnet/core/security/
- [security-review-report.md](../../../docs/templates/security-review-report.md)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
- [quality-gates.md](../../../docs/engineering/quality-gates.md)
