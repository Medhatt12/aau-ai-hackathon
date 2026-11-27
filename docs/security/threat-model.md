# SpacePulse — Threat Model (MVP)

| Field | Value |
|---|---|
| Owner | security-engineer |
| Status | DRAFT v1 (INIT-T07) — rulings in §8 PROPOSED, awaiting human confirmation |
| Date / basis | 2026-11-27; architecture docs as of INIT-T02/T06 (no code yet — all controls `OPEN` until verified) |
| Scope | FEAT booking, live board, occupancy/ghost release, EcoPoints/penalties/appeals, Eco/Comfort indicator, simulator, optional PSoC Edge E84; Lost & Found (simulated) privacy only |
| Out of scope | Internet exposure, SSO/IdP, multi-tenant isolation (DEC-003: single org seam only), on-device Lost & Found model, production hosting |
| Related | [security-boundaries](../architecture/security-boundaries.md), ADR-0006, ADR-0007, ADR-0009, [security-requirements](security-requirements.md) |

## 1. Data flow and trust boundaries

```mermaid
flowchart LR
  subgraph TB0["Untrusted: demo LAN / user devices"]
    br["Browser + Angular SPA"]
    e84["PSoC Edge E84 kit"]
  end
  subgraph TB1["Compose network (trusted runtime)"]
    ng["nginx :8080"]
    api["Backend API + SignalR hub"]
    ing["MQTT ingress adapter (MQTTnet)"]
    mq["Mosquitto :1883"]
    sim["Python simulator (sim-* creds)"]
    db[("SQLite volume")]
    logs[("Container logs")]
  end
  subgraph TB2["Host secrets / operator"]
    env[".env (git-ignored)"]
    pw["mosquitto passwd + acl"]
    op["Operator / demo presenter"]
  end
  subgraph TB3["CI/CD"]
    ci["GitHub Actions + registries"]
  end
  br -- "B1 HTTP(S) JSON + cookie; WS hub" --> ng --> api
  e84 -- "B2 MQTT 1883 user/pass: derived telemetry, status, ack" --> mq
  mq -- "B2 cmd: setIndicatorMode" --> e84
  sim -- "B3 MQTT user/pass" --> mq
  mq -- "B4 subscribed topics" --> ing --> api
  api -- "cmd publish" --> mq
  api --> db
  api --> logs
  env -.-> api & sim
  pw -.-> mq
  op -. "B5 compose, .env, simulator CLI" .-> TB1
  ci -. "B6 images, deps, secrets" .-> TB1
```

## 2. Assets

| ID | Asset | Sensitivity | Notes |
|---|---|---|---|
| A1 | Demo user credentials, session cookie | High | env passwords, hashed in DB; cookie = full account access for 8 h |
| A2 | Bookings (booker, title, times) | Medium (personal data) | BR-009: name/title hidden from other employees |
| A3 | EcoPoints ledger, penalties, appeals, reliability score | Medium–High (behavioural evaluation of a person) | BR-022/023: owner + FM only |
| A4 | Derived occupancy/noise/item events | Medium | Room-level, but joinable with bookings ⇒ reveals who was (not) present |
| A5 | Device + backend MQTT credentials | High | Device spoofing ⇒ false vacancy ⇒ auto-release/penalty |
| A6 | Indicator commands | Low (safety-bounded) | LED/display only (BR-025) |
| A7 | Integrity of room state & audit trail | High | Drives auto-release and penalties |
| A8 | Secrets/config, SQLite file, logs | High | Not exposed by any service |
| A9 | Build supply chain (NuGet, npm, pip, base images) | High | |

## 3. Actors

| Actor | Trust | Capability |
|---|---|---|
| Employee | Authenticated, low privilege | Own bookings, own points, appeals |
| FacilityManager | Authenticated, elevated | All bookings, evidence, appeal decisions, device fault marking |
| Anonymous LAN user | Untrusted | Reach nginx :8080 and Mosquitto :1883 (when published for E84) |
| Malicious insider (employee) | Authenticated | Wants others' booking details, more points, or to harm a colleague's score |
| Device / simulator | Credentialed machine | Publish own topics only |
| Operator / presenter | Trusted, host access | `.env`, compose, simulator CLI (demo controls, ADR-0009) |
| CI / dependency supplier | Semi-trusted | Code that runs in build and runtime |

## 4. STRIDE threats

L/I = likelihood/impact (L/M/H). Rating: H/H=CRITICAL, H/M or M/H=MAJOR, M/M=MINOR-high, else MINOR. Status for all: `OPEN` (no implementation yet). Owner = implementer; verification in [security-requirements](security-requirements.md).

| ID | Bnd | STRIDE | Threat | L/I | Rating | Mitigation (SEC-REQ) | Owner | When |
|---|---|---|---|---|---|---|---|---|
| TM-01 | B1 | S | Password guessing / default or weak demo passwords on login | M/H | MAJOR | Env-only passwords, startup refuses missing/short/placeholder; login rate limit 5/min/IP; generic error (SEC-REQ-01,02,03) | dotnet-developer | ITER-00 |
| TM-02 | B1 | S/I | Session cookie theft (XSS, plain HTTP on LAN) | L/H | MINOR | HttpOnly, `__Host-`, SameSite=Strict, Secure when HTTPS; Angular default escaping, no `bypassSecurityTrust*`; CSP header (SEC-REQ-04,22) | dotnet/angular | ITER-00 |
| TM-03 | B1 | T | CSRF on state-changing POSTs (incl. body-less check-in/release/logout) from same-site origins (other `localhost` ports) | M/M | MAJOR | Global unsafe-method filter: require `application/json` + Origin allow-list; no CORS; no GET side effects (SEC-REQ-05; ruling §8b) | dotnet-developer | ITER-00 |
| TM-04 | B1 | E | BOLA: Employee reads/acts on another user's booking/points/appeal by ID | H/M | MAJOR | Ownership check inside use case, 404 for others' bookings (B3), 403 on actions; tests per endpoint (SEC-REQ-06,07) | dotnet-developer | ITER-01 |
| TM-05 | B1 | E | Function-level authz bypass (Employee calls R5, appeal decision, FM cancel, device-fault) | M/H | MAJOR | Endpoint role policy + use-case check; deny-by-default fallback policy (SEC-REQ-06) | dotnet-developer | ITER-01/03 |
| TM-06 | B1 | I | Booker name/title leaked via R3/R4, SignalR `board`, ProblemDetails or logs (BR-009) | M/M | MINOR | Separate DTOs for board vs owner; snapshot tests; no internals in errors (SEC-REQ-08,09) | dotnet-developer | ITER-01/02 |
| TM-07 | B1 | E/I | SignalR: unauthenticated negotiate, joining another user's group, cross-site WebSocket hijack | L/M | MINOR | `[Authorize]` hub, server-side group join only, no client methods, Origin check on hub (SEC-REQ-10) | dotnet-developer | ITER-02 |
| TM-08 | B1 | D | Request flooding / large bodies / long schedule ranges | M/L | MINOR | Body size limit, range caps (7 d / 24 h), global rate limit per user (SEC-REQ-11) | dotnet-developer | ITER-01 |
| TM-09 | B2 | S/I | Sniffing plain MQTT on LAN → device password reuse → spoofed telemetry | M/H | MAJOR | Isolated demo LAN, throw-away per-device creds, rotate after event, ACL `%u`; TLS later (ruling §8a, SEC-REQ-13,14) | iot-engineer | ITER-03 |
| TM-10 | B2/B3 | S/T | Spoofed/forged telemetry for another room (false `vacant` ⇒ auto-release, penalty, Eco) | M/H | MAJOR | Broker auth + ACL binds topic to username; adapter: payload `deviceId` == topic, registry room/source, seq/bootId, dedup (SEC-REQ-13,15) | iot-engineer / dotnet | ITER-02 |
| TM-11 | B4 | T/D | Malformed/oversized/replayed messages; ingress flood exhausting channel | M/M | MINOR | Size ≤ 2 KB, schema `additionalProperties:false`, bounded channel drop-oldest, broker `max_packet_size`, per-client limits (SEC-REQ-15,16) | dotnet-developer | ITER-02 |
| TM-12 | B2 | T | Rogue command to a device (fake backend publishes `cmd`) | L/L | MINOR | Only backend user may write `cmd`; command schema allows only `eco`/`comfort` indicator; device validates (SEC-REQ-13,17) | iot / embedded | ITER-03 |
| TM-13 | B2 | E (safety) | Indicator command extended to mains/HVAC | L/H | MINOR | BR-025 contract scope; new actuator = new major contract + human approval (§7) | architect | all |
| TM-14 | B3 | S | Simulated data presented as physical (evidence mislabel) | M/M | MINOR | `source` ⇔ `sim-` prefix, registry-derived class; HW-REMOTE set only by registry (SEC-REQ-15) | dotnet-developer | ITER-02 |
| TM-15 | B4 | T | Retained status poisoning / stale retained `online` after decommission | L/M | MINOR | Status never sets occupancy; ACL; operator clears retained on decommission | iot-engineer | ITER-02 |
| TM-16 | domain | T/R | Wrongful automatic penalty from spoofed/faulty telemetry or clock skew; user cannot contest | M/M | MAJOR | Ruling §8c: penalty gating, evidence snapshot, appeal, FM fault reversal, audit (SEC-REQ-18) | dotnet-developer / PO | ITER-03 |
| TM-17 | domain | R | Disputes on who cancelled/released/decided an appeal | M/L | MINOR | Append-only ledger; actor + timestamp on booking transitions and appeal decisions (SEC-REQ-19) | dotnet-developer | ITER-01/03 |
| TM-18 | B5 | I | Secrets committed (`.env`, passwd, device configs) or printed in logs | M/H | MAJOR | `.gitignore`, `.env.example` placeholders, CI secret scan, log redaction (SEC-REQ-20,21) | devops / all | ITER-00 |
| TM-19 | B1/B4 | I | PII/secrets in logs (passwords, titles, names, payload bodies, cookies) | M/M | MINOR | Structured logs with IDs only; no body logging (SEC-REQ-21) | all devs | ITER-00 |
| TM-20 | B6 | T | Vulnerable/malicious dependency or unpinned base image | M/H | MAJOR | Lockfiles, `dotnet list package --vulnerable`, `npm audit`, `pip-audit` in CI; pinned digests (SEC-REQ-23,24) | devops | ITER-00 |
| TM-21 | TB1 | E | Container breakout impact / exposed internal ports (SQLite, backend direct) | L/M | MINOR | Non-root, read-only FS where cheap, only nginx and (opt.) 1883 published, no Podman socket mounts (SEC-REQ-25) | devops | ITER-00 |
| TM-22 | B5 | E | Demo controls (scenario/reset, timer override) reachable by users | L/M | MINOR | Demo controls stay in simulator CLI (ADR-0009); any future endpoint = FM-only + env-gated (SEC-REQ-26) | architect | Later |
| TM-23 | B1 | I | User enumeration via login errors/timing | L/L | MINOR | Same 401 `auth.invalid-credentials`; hash dummy on unknown user (SEC-REQ-02) | dotnet-developer | ITER-00 |

## 5. Privacy analysis (LINDDUN-lite)

### 5.1 Data inventory and retention

| Data | Personal? | Purpose | Retention (MVP) | Visibility |
|---|---|---|---|---|
| Demo user (email, display name, role, password hash) | Yes | AuthN | Life of demo DB | Self; FM sees display names |
| Booking (booker, title, times, status, cancel reason, actor) | Yes | Core | **Proposed: 90 days after end, then delete/anonymise** (PO to confirm; no rule exists today) | Booker + FM; others: "Booked" + span (BR-009) |
| Raw occupancy/noise/item events | Indirect (linkable to booking) | Live state, ghost evidence | **7 days** (BR-017) via retention job | FM via R5 evidence only |
| Aggregates (Eco hours, room utilisation) | No (if room-level, no user ID) | Dashboard | Longer allowed | All |
| EcoPoints ledger, appeals, reliability | Yes (evaluative) | Gamification | **Proposed: 90 days / end of event**; appeal evidence snapshot kept with appeal | User + FM; no public ranking (BR-022) |
| Lost & Found alerts | Yes (linked to booker) | Notify booker | **7 days** (BR-027) | Booker or FM only |
| Logs | Pseudonymous (user ID) | Ops | Container log rotation; **≤ 7 days** recommended | Operator |

### 5.2 Privacy threats

| ID | Category | Threat | Control |
|---|---|---|---|
| TM-P1 | Identifiability / Disclosure | Occupancy + booking joins reveal individual (non-)attendance | Room-level only; R5 FM-only; 7-day raw retention; no per-person fields (`additionalProperties:false`) |
| TM-P2 | Detectability | Public board reveals who booked | BR-009 DTO split; board shows status/evidence only |
| TM-P3 | Non-compliance (BR-030) | Raw audio/video/images transmitted | Schema rejects extra fields; noise level computed on device; broker capture check for E84 (US-026-AC1); no cameras; never recommend facial recognition |
| TM-P4 | Disclosure (Lost & Found) | Alert reveals other users or item imagery | Flag + confidence only, no image; recipient = last booker ≤ 30 min, else FM room-level; text "Potential item" (BR-027) |
| TM-P5 | Unawareness | Occupants unaware of sensing | Room notice (sign on kit/display: "presence + noise level, no audio/video recorded"); demo script mention |
| TM-P6 | Linkability | Gamification profiling / public shaming | No leaderboard of penalties; reliability not used for restrictions (BR-023) |
| TM-P7 | Disclosure | Notifications contain other users' data | In-app only, no other-user data (BR-031) |

## 6. Residual / accepted risks (to orchestrator as risk candidates)

| Risk | Proposed owner | Ref |
|---|---|---|
| Plain MQTT on demo LAN (TM-09) | human (DEC pending) | TR-06, §8a |
| Cookie not revoked server-side on logout (stateless cookie, 8 h) | product-owner | demo only |
| Demo passwords shared among team | human | rotate after event |

## 7. Safety boundary
Hardware prototypes never control mains-powered equipment, HVAC, lighting or building safety systems. The only command is `setIndicatorMode` (`eco`/`comfort`) on a simulated or low-voltage LED/display (BR-025, mqtt:command@v1 §2). Any other actuation is a threat-model trigger and needs architect + security review and human approval.

## 8. Decisions (PROPOSED — human confirmation required)

### 8a. Plain MQTT 1883 on demo LAN for the E84 — **ACCEPTABLE for the hackathon demo only**, with all compensating controls:
1. Isolated network (dedicated hotspot/router, WPA2/3, not venue/eduroam Wi-Fi); 1883 published only when the E84 is in use; host firewall limits 1883 to that subnet.
2. `allow_anonymous false`; unique per-device throw-away credentials (≥ 20 random chars), never reused elsewhere; rotated/destroyed after the event.
3. ACL `%u` pattern: device writes only own telemetry/status/ack, reads only own `cmd`; verified by compose smoke test (device A cannot publish B's topic or read B's `cmd`).
4. Backend ingress checks: payload `deviceId` == topic, registry room + source, size, seq/bootId, dedup.
5. Payload carries no PII/raw media; commands are indicator-only — sniffing exposes only room-level derived data.
6. Penalty safeguards of 8c apply (spoofed vacancy cannot silently cost points).
7. Documented as accepted risk with DEC ID; TLS 8883 is mandatory for any non-demo deployment or if the E84 must join a shared network.

### 8b. CSRF — **SameSite=Strict + JSON-only is SUFFICIENT for MVP; no antiforgery token**, conditional on:
1. Enforcement is **global** for all unsafe methods (POST/PUT/PATCH/DELETE), including body-less endpoints (B5 check-in, B6 release, A2 logout) and A1 login: reject (415) unless `Content-Type: application/json` — not left to model binding.
2. Additionally verify `Origin` (fallback `Referer`) equals the configured app origin for unsafe methods and for hub negotiate/WebSocket upgrade. Reason: SameSite is *site*-based; other apps on `localhost:*` are same-site and would receive the cookie. Origin check closes this cheaply.
3. No CORS policy; no state change on GET; SignalR hub exposes no client methods.
If any of 1–3 cannot be met, ASP.NET Core antiforgery (header token) becomes mandatory.

### 8c. Automatic penalties from sensor data — **YES, a real abuse/fairness risk (TM-16, MAJOR)**. Spoofed or faulty `vacant` telemetry, a stolen device credential, sensor blind spots, or clock skew can produce a Verified ghost ⇒ auto-release + −15. Required before penalties are enabled (ITER-03):
1. Penalties only from evidence that passed all ingress checks; events flagged `clockSkew`, `late`, or from a device with status changes/reboot inside the window ⇒ booking classified Unverified (no penalty).
2. Persist an immutable evidence snapshot (intervals, evidence class, device ID, coverage) with the penalty ledger entry; FM sees it in the appeal.
3. Manual check-in always wins; check-in arriving during grace is never overridden by sensor data.
4. Penalty never silent: in-app notice with "appeal" action; BR-020 cap (1/day, floor 0) and BR-021 auto-reversal on device fault kept.
5. Proposed for PO: `SIMULATED`-evidence penalties labelled "demo" and never used outside demo users; penalties feature-flagged off if appeal workflow is unavailable (BR-020).
6. Anomaly guard (cheap): if one device flips > N rooms/states abnormally or a device ID publishes from two client IDs, mark device suspect ⇒ Unverified.

## 9. Findings against proposed architecture (route to architect via orchestrator)

| ID | Sev | Finding | Recommendation |
|---|---|---|---|
| F-01 | MAJOR | mqtt-telemetry §4 step 3 requires `deviceId == authenticated MQTT username`; a subscribing MQTTnet client does **not** receive the publisher's username (MQTT 3.1.1/5). The check is unimplementable at the adapter. | Make broker ACL `%u` the binding control (topic ⇔ username) and require an ACL smoke test; adapter checks payload `deviceId` == topic. Fix contract text. |
| F-02 | MINOR | ACL topic mismatch: security-boundaries §2 uses `.../%u/command`; mqtt:command@v1 uses `.../cmd`. | Align to contract (`cmd`); generate ACL from contract constants. |
| F-03 | MAJOR | CSRF control relies on Content-Type, but B5/B6/A2 have no body — model binding won't enforce it. | Global filter per §8b. |
| F-04 | MINOR | No retention rule for bookings, ledger, appeals, logs. | PO to add BR; proposals in §5.1. |
| F-05 | MINOR | `Unknown`-safe ghost logic doesn't exclude `clockSkew`/reboot windows from Verified. | Add to BR-012 (per §8c.1). |

## 10. Update triggers
New trust boundary or exposure (internet, shared Wi-Fi), new sensor modality or data field, new actuator/command type, IdP/SSO, multi-org activation, demo-control endpoint, new external integration, security incident, any CRITICAL finding.

## 11. Change log
| Date | Change |
|---|---|
| 2026-11-27 | v1 initial model, rulings 8a–8c proposed (INIT-T07). |
