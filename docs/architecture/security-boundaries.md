# SpacePulse — Security Boundaries

| Field | Value |
|---|---|
| Owner | architect (threat model detail: security-engineer) |
| Status | PROPOSED (INIT-T02) |
| Version | 1 (2026-11-27) |
| Related | ADR-0006, ADR-0007, BR-002, BR-009, BR-017, BR-025, BR-030 |

## 1. Trust boundaries

```mermaid
flowchart LR
  subgraph TB0[Untrusted: user devices / LAN]
    br[Browser + SPA]
    e84[E84 kit]
  end
  subgraph TB1[Compose network — trusted runtime]
    nginx[frontend nginx :8080]
    api[backend]
    mq[Mosquitto :1883]
    sim[simulator]
    db[(SQLite volume)]
  end
  subgraph TB2[Host secrets]
    env[.env / env vars<br/>demo passwords, MQTT creds]
    pw[mosquitto passwd + acl]
  end
  br -- "B1 HTTP(S) cookie" --> nginx --> api
  e84 -- "B2 MQTT user/pass + ACL" --> mq
  sim -- "B3 MQTT user/pass + ACL" --> mq
  mq -- "B4 MQTT backend creds" --> api
  api --> db
  env -.-> api & sim
  pw -.-> mq
```

| Boundary | Crossing | Threats (STRIDE short) | Controls |
|---|---|---|---|
| B1 | Browser → nginx → API/hub | Spoofing, CSRF, elevation, info disclosure | Cookie auth (HttpOnly, SameSite=Strict, `__Host-`), global CSRF filter (F-03: `Content-Type: application/json` on **all** state-changing requests incl. body-less, Origin check on those and on hub negotiate/connect), no CORS policy, no state-changing GET, role + ownership checks server-side, BR-009 filtering, rate-limited login, ProblemDetails without internals |
| B2 | E84 → broker (LAN) | Spoofed device, eavesdropping, flooding | Per-device credentials, ACL `%u`, `allow_anonymous false`; payload validation; TLS 8883 optional (plain = accepted demo risk, human confirm); `max_inflight`/message size limits |
| B3 | Simulator → broker | Simulator posing as physical | Separate credentials per simulated device (`sim-*`), registry source class SIMULATED, source mismatch rejected |
| B4 | Broker → backend | Malformed/oversized/replayed messages | Publisher identity enforced by broker ACL (`%u`) only — backend cannot see the publisher username (F-01); adapter checks schema, size limit, topic deviceId == payload deviceId, deviceId registered, payload roomId == registered room, source class; `bootId`/`seq` ordering, backend receipt time authoritative |
| — | Backend → device commands | Unsafe actuation | Commands only `Comfort`/`Eco` indicator values; no mains/safety targets (BR-025) |

Not in scope: internet exposure. The stack runs on a demo machine/LAN only. nginx serves HTTP on localhost; HTTPS optional for LAN demo. The auth cookie is always `Secure` (`__Host-` prefix; accepted by browsers on `http://localhost`) — see [ADR-0007 revision note](decisions/ADR-0007-demo-authentication.md#revision-note--2026-11-27-iter-00-a1-clarification-decision-unchanged). nginx additionally exposes anonymous `/health/live` and `/health/ready` (live: plain text; ready: JSON with only check names + `Healthy`/`Unhealthy`, no internals).

## 2. Authentication and authorization

| Principal | AuthN | AuthZ |
|---|---|---|
| Employee | Seeded user, password from env, cookie session | Own bookings: create, cancel (before start), check-in, release; own EcoPoints, appeal |
| FacilityManager | Same | Employee rights + cancel any booking (reason), all booking details, R5 occupancy evidence, appeal decisions, device fault marking |
| SignalR connection | Same cookie at negotiate | Auto-join `board` + own `user:{id}` only; no client methods |
| Device (E84/sim) | Mosquitto username = deviceId + password | ACL per mqtt contracts (`spacepulse/v1/{orgId}/devices/{deviceId}/{telemetry\|status\|cmd\|ack}`, MVP orgId `aau`): `pattern write spacepulse/v1/aau/devices/%u/telemetry`, same for `status`, `ack`; `pattern read spacepulse/v1/aau/devices/%u/cmd`. Verified by automated ACL smoke test (ADR-0006) |
| Backend MQTT client | Dedicated username/password | Read `…/devices/+/{telemetry\|status\|ack}`; write `…/devices/+/cmd` |
| Broker health user | Dedicated, read `$SYS` only | Health check only |

Authorization rule location: endpoint policy (role) **plus** use-case check (ownership) inside the owning module — never only in the UI.

## 3. Input validation points

| # | Point | Validates |
|---|---|---|
| V1 | REST model binding + endpoint filters | Types, required fields, UTC, length limits (title ≤ 100, appeal reason ≤ 500), ranges |
| V2 | Booking use case | BR-003…BR-008 invariants; ownership; state transitions |
| V3 | DB constraints | Slot-claim UNIQUE (BR-006/007), FK within module, NOT NULL |
| V4 | Broker | Credentials, ACL, max packet size |
| V5 | DeviceIntegration adapter | JSON schema, identity triple, registry, room, source, order, size |
| V6 | SPA | UX-only validation (15-min steps), never trusted |

## 4. Secrets and data protection

| Item | Handling |
|---|---|
| Demo user passwords, MQTT credentials | `.env` (git-ignored) / CI secrets; `.env.example` with placeholders; generator script for mosquitto `passwd`; secret scanning in CI |
| Password storage | `PasswordHasher<T>` hash in DB; never logged |
| Personal data | Names/emails of demo users only; logs carry user ID, never names, titles or credentials |
| Sensor data | Derived only; occupancy events 7-day retention job (BR-017); no media fields accepted by schema (BR-030) |
| SQLite file | Volume on demo machine; not exposed by any service |

## 5. Open items for security-engineer
1. Threat model sign-off for B2 plain MQTT on LAN (TR-06).
2. ~~Confirm CSRF approach~~ — resolved per F-03 ruling (b), see ADR-0007; fallback is antiforgery tokens if the filter cannot be applied uniformly.
3. Credential rotation/provisioning steps for E84 kits.
