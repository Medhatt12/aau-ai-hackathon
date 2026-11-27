# SpacePulse — Security & Privacy Requirements (MVP)

| Field | Value |
|---|---|
| Owner | security-engineer |
| Status | DRAFT v1 (INIT-T07) — for architect/product-owner acceptance |
| Date | 2026-11-27 |
| Source | [threat-model.md](threat-model.md) (TM-##), ADR-0006/0007/0009, BR-002/009/012/017/020/021/022/025/027/030/031 |

Each requirement must be met (and its verification passing) by the end of the listed iteration; it then becomes a regression gate. Iterations: **ITER-00** foundation, **ITER-01** booking, **ITER-02** occupancy/live board, **ITER-03** rewards/penalties/Eco/hardware. Owner = implementing role; security-engineer reviews.

## 1. Authentication and session

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-01 | Demo users and passwords only from env/config (`SpacePulse:DemoUsers:*`); app fails to start if a password is missing, < 12 chars, or equals a placeholder from `.env.example`. Hash with `PasswordHasher<T>`. | TM-01 | ITER-00 | Startup test with missing/placeholder password ⇒ exit ≠ 0 | dotnet-developer |
| SEC-REQ-02 | Login returns identical 401 `auth.invalid-credentials` for unknown user and wrong password; verify a dummy hash for unknown users. | TM-01, TM-23 | ITER-00 | Integration test | dotnet-developer |
| SEC-REQ-03 | Login rate limit 5/min per IP ⇒ 429 `auth.rate-limited`. | TM-01 | ITER-00 | Integration test (6th attempt ⇒ 429) | dotnet-developer |
| SEC-REQ-04 | Cookie `__Host-spacepulse`: HttpOnly, SameSite=Strict, Path=/, Secure when served via HTTPS, sliding 8 h; logout deletes cookie; no token in localStorage/URL. | TM-02 | ITER-00 | Header assertion test | dotnet-developer |
| SEC-REQ-05 | CSRF (ruling 8b): global filter for all unsafe methods (incl. body-less B5, B6, A2 and A1) ⇒ 415 unless `Content-Type: application/json`; 403 unless `Origin` (fallback `Referer`) equals configured app origin; no CORS policy; GET never mutates state. | TM-03 | ITER-00 | Tests: form/`text/plain` POST ⇒ 415; foreign Origin ⇒ 403; body-less check-in without JSON CT ⇒ 415 | dotnet-developer |

## 2. Authorization (per endpoint / hub)

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-06 | Deny-by-default fallback policy (every endpoint authenticated unless `[AllowAnonymous]`, only A1). Role matrix: A2/A3/S1/R1–R4/B1/B2 = any signed-in; R5 = FacilityManager; B3 = owner or FM; B4 = owner or FM (FM on others' booking requires reason); B5 = owner only; B6 = owner or FM; planned `GET /ecopoints/me` = self; `POST .../appeal` = entry owner; `GET /appeals`, `POST /appeals/{id}/decision`, device-fault marking = FM. | TM-05 | ITER-01 (bookings), ITER-03 (rewards) | Matrix test: unauthenticated ⇒ 401, wrong role ⇒ 403, for every route (route list enumerated from endpoint data source so new routes fail closed) | dotnet-developer |
| SEC-REQ-07 | Object-level checks in the owning module's use case (not only UI/endpoint): Employee requesting another user's booking on B3 ⇒ 404; actions ⇒ 403 (US-012-AC3). Appeals only on own ledger entries; FM cannot decide an appeal on own penalty. | TM-04 | ITER-01 / ITER-03 | Cross-user tests (Ben vs Emma) per endpoint | dotnet-developer |
| SEC-REQ-08 | BR-009/BR-022 visibility: board/schedule DTOs for non-owners contain no booker name, title or cancel reason; points/penalties/reliability never on board or to other employees. Separate DTO types, not conditional nulling only. | TM-06, TM-P2 | ITER-01 / ITER-03 | JSON snapshot tests on R3/R4 and `RoomStatusChanged` as other employee | dotnet-developer |
| SEC-REQ-09 | Errors as ProblemDetails without stack traces, SQL, file paths or other users' data; Development exception page disabled outside `Development`. | TM-06 | ITER-00 | Test forcing 500 ⇒ generic `detail` | dotnet-developer |
| SEC-REQ-10 | SignalR hub `[Authorize]`; negotiate unauthenticated ⇒ 401; groups joined server-side only (`board`, own `user:{id}`); no client→server methods; Origin check on negotiate/upgrade; `MyBookingChanged` only to booker. | TM-07 | ITER-02 | Hub integration tests incl. foreign Origin rejected | dotnet-developer |

## 3. Input validation

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-11 | HTTP: request body ≤ 16 KB; length limits (title ≤ 100, reason ≤ 500); UTC/15-min checks server-side; range caps (schedule ≤ 7 d, R5 ≤ 24 h); per-user rate limit on mutating endpoints (e.g. 60/min) — cheap via built-in limiter. | TM-08 | ITER-01 | Validation tests per rest-api-v1 §3 | dotnet-developer |
| SEC-REQ-12 | SignalR: max message size default (32 KB) kept; no inbound methods. Angular: no `innerHTML` with user data, no `bypassSecurityTrust*`. | TM-07, TM-02 | ITER-02 | Lint rule / review | angular-developer |
| SEC-REQ-15 | MQTT ingress applies mqtt-*-v1 checks in order: size, JSON Schema (`additionalProperties:false`, format assertions), payload `deviceId` == topic segment, registry active + room + `source`⇔`sim-`, dedup, seq/bootId, clock skew, late. Rejections logged with reason + deviceId only (no payload). Evidence class set by backend/registry only. | TM-10, TM-11, TM-14, TM-P3 | ITER-02 | Contract fixtures I-01…I-10 + status/ack fixtures | dotnet-developer |
| SEC-REQ-16 | Ingress resilience: bounded channel (drop-oldest + counter); Mosquitto `max_packet_size 4096`, `max_inflight_messages`, `max_queued_messages` set; backend subscribes per-device/`+`, never `#`. | TM-11 | ITER-02 | Flood test with simulator (1 k msgs) ⇒ backend healthy, counters increase | dotnet / iot |
| SEC-REQ-17 | Devices/simulator validate commands (schema, own `deviceId`, `expiresAt`, dedup 16); only `setIndicatorMode` eco/comfort; boot default comfort. | TM-12, TM-13 | ITER-03 | Fixtures C-01…C-05 on simulator; E84 manual check | python / embedded |

## 4. Device authentication & ACL

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-13 | Mosquitto `allow_anonymous false`; one credential per device (username = deviceId, incl. each `sim-*`), one backend user, one health user (`$SYS` read only). ACL via `pattern` `%u`: device write `spacepulse/v1/aau/devices/%u/{telemetry,status,ack}`, read `.../%u/cmd`; backend read telemetry/status/ack, write `cmd`. passwd/acl generated locally from templates, git-ignored. Topic strings taken from the contracts (`cmd`, not `command` — finding F-02). | TM-09, TM-10, TM-12 | ITER-00 (broker + sim heartbeat), ITER-02 (full ACL) | Compose smoke: anonymous connect refused; `sim-a` publishing to `sim-b/telemetry` dropped; `sim-a` cannot subscribe `sim-b/cmd` | iot-engineer / devops |
| SEC-REQ-14 | E84 on plain 1883 only under ruling 8a controls: isolated demo network, firewall to that subnet, throw-away creds ≥ 20 random chars, rotation after event, DEC recorded. Credentials provisioned to the kit via local build-time config file that is git-ignored; never in firmware source. TLS 8883 required beyond the demo. | TM-09 | ITER-03 | Demo checklist item signed; `git grep` for device password returns nothing | embedded / iot |

## 5. Domain integrity & fairness

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-18 | Penalty safeguards (ruling 8c): Verified ghost requires BR-012 **and** no `clockSkew`/`late`/device reboot or status gap in the window; immutable evidence snapshot stored with the penalty; manual check-in during grace always wins; user notified with appeal action; BR-020 caps; BR-021 auto-reversal on device fault; penalties feature-flag off unless appeals are live. | TM-16 | ITER-03 | Tests: skewed/rebooted window ⇒ Unverified; spoofed-vacant with check-in ⇒ no penalty; reversal entry on fault | dotnet-developer |
| SEC-REQ-19 | Audit: booking transitions, FM cancellations (with reason), appeal decisions and device-fault marks record actor userId + UTC time; ledger append-only (no UPDATE/DELETE path). | TM-17 | ITER-01 / ITER-03 | Repository test: no update/delete on ledger; audit fields asserted | dotnet-developer |

## 6. Secrets, logging, privacy

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-20 | Secrets only via env/`.env` (git-ignored) and CI secrets; `.env.example` with placeholders only; mosquitto passwd/acl and device config git-ignored; CI secret scanning (e.g. gitleaks) on every PR. | TM-18 | ITER-00 | CI secret-scan job green; `.gitignore` reviewed | devops |
| SEC-REQ-21 | Logging: structured, user/device IDs only; never passwords, cookies, `Authorization`/`Cookie` headers, booking titles, display names, emails, appeal text or MQTT payload bodies; request logging excludes bodies. Log retention ≤ 7 days (rotation). | TM-18, TM-19 | ITER-00 | Log-capture test on login + booking create; review | all devs |
| SEC-REQ-22 | Security headers via nginx: `Content-Security-Policy` (self; `connect-src 'self' ws: wss:` same origin), `X-Content-Type-Options: nosniff`, `Referrer-Policy: same-origin`, `X-Frame-Options: DENY`/`frame-ancestors 'none'`; `server_tokens off`. | TM-02 | ITER-00 | curl header check in smoke test | devops / angular |
| SEC-REQ-27 | Data minimisation & retention: telemetry schemas carry derived values only (BR-017/030); raw occupancy events deleted after 7 days by idempotent job; Lost & Found alerts deleted after 7 days (BR-027); proposed booking/ledger retention 90 days after end (PO decision); no personal data on public board; notifications in-app, no other users' data (BR-031). | TM-P1…P7 | ITER-02 (telemetry), ITER-03 (ledger), later (L&F) | Retention job test with clock; schema fixture I-02 | dotnet / PO |
| SEC-REQ-28 | Transparency: room notice on kit/display and in UI help: "Presence and noise level detected on device; no audio, video or images recorded." No cameras or facial recognition in any iteration. | TM-P3, TM-P5 | ITER-03 | Demo checklist | product-owner / embedded |

## 7. Supply chain & containers

| ID | Requirement | TM | Iter | Verification | Owner |
|---|---|---|---|---|---|
| SEC-REQ-23 | Dependency scanning in CI: `dotnet list package --vulnerable --include-transitive`, `npm audit --omit=dev --audit-level=high`, `pip-audit`; HIGH/CRITICAL fail the build unless a dated exception exists in `docs/security/`. Lockfiles committed (`packages.lock.json`, `package-lock.json`, pinned `requirements.txt`). | TM-20 | ITER-00 | CI job | devops |
| SEC-REQ-24 | Base images pinned by digest (incl. `eclipse-mosquitto:2`, tag currently UNVERIFIED); official images only. | TM-20 | ITER-00 | Compose review | devops |
| SEC-REQ-25 | Containers run as non-root, `no-new-privileges`, drop capabilities, read-only root FS where cheap (nginx, simulator); only nginx :8080 published (1883 only in E84 profile); SQLite volume not mounted into other services; no Podman socket mounts; healthchecks without credentials in args. | TM-21 | ITER-00 | `podman inspect` check in smoke test | devops |
| SEC-REQ-26 | Demo controls (scenario run/reset, timer overrides) remain operator-only (simulator CLI, env); any future HTTP endpoint must be FM-only, disabled unless `DemoMode=true`, and shown in UI (BR-014). | TM-22 | Later (FEAT-012) | Review when introduced | architect |

## 8. Iteration gate summary

| Iteration | Must pass |
|---|---|
| ITER-00 | 01–05, 09, 13 (broker auth + sim heartbeat), 20–25 |
| ITER-01 | 06–08 (bookings), 11, 19 (booking audit) |
| ITER-02 | 10, 12, 13 (full ACL smoke), 15, 16, 27 (telemetry retention) |
| ITER-03 | 06–08 (rewards/appeals), 14, 17, 18, 19 (ledger), 27 (ledger retention), 28 |

## 9. Change log
| Date | Change |
|---|---|
| 2026-11-27 | v1 initial requirements (INIT-T07). |
