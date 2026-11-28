# Contract `rest:spacepulse-api@v1`

| Field | Value |
|---|---|
| Owner | architect (implementation: dotnet-developer; consumer: angular-developer) |
| Status | Accepted (architect, ITER-00-A1, 2026-11-27) — consumers dotnet-developer / angular-developer notified via orchestrator |
| Base path | `/api/v1` (same origin via nginx) |
| Auth | Cookie `__Host-spacepulse` ([ADR-0007](../decisions/ADR-0007-demo-authentication.md), always `Secure` — see revision note); all endpoints except login and `/health/*` require it |
| Rules | BR-002…BR-016 |

Conventions: see [README](README.md#shared-conventions). **CSRF rule (ADR-0007, F-03):** every POST (incl. A1, A2, B4, B5, B6) must send `Content-Type: application/json` — body-less actions send `{}` — and a same-origin `Origin` header (browsers do this automatically); otherwise 415 `request.json-required` / 403 `request.origin-invalid`. GET requests never change state. Times in requests must be UTC (`Z`); booking times must be on 15-min boundaries.

## 1. Endpoints

| # | Method & path | Role | Purpose / story | Success |
|---|---|---|---|---|
| A1 | `POST /auth/login` `{email, password}` | anonymous | Sign in (US-002) | 200 `Me` + cookie |
| A2 | `POST /auth/logout` `{}` | any | Sign out | 204 |
| A3 | `GET /auth/me` | any | Current user | 200 `Me` |
| S1 | `GET /settings/timers` | any | Effective timers + `isDemoOverride` flags (BR-014, US-011-AC7) | 200 `Timers` |
| R1 | `GET /rooms` | any | Room catalog | 200 `Room[]` |
| R2 | `GET /rooms/availability?startUtc=&endUtc=&attendees=` | any | Free rooms for slot (US-003) | 200 `Room[]` (capacity ≥ attendees, no claim in slots), sorted by name |
| R3 | `GET /rooms/{roomId}/schedule?fromUtc=&toUtc=` (≤ 7 d) | any | Bookings of a room, visibility-filtered (BR-009) | 200 `ScheduleItem[]` |
| R4 | `GET /rooms/status` | any | **Board snapshot** (resync for SignalR) | 200 `RoomStatusSnapshot` |
| R5 | `GET /rooms/{roomId}/occupancy?fromUtc=&toUtc=` (≤ 24 h) | FacilityManager | Occupancy evidence (appeals, BR-021) | 200 `OccupancyEvidence` |
| B1 | `POST /bookings` `{roomId, startUtc, endUtc, attendees, title}` | any | Create (US-004/005) | 201 `Booking`, `Location` |
| B2 | `GET /bookings/mine?fromUtc=&toUtc=` | any | My bookings (US-006) | 200 `Booking[]` by start |
| B3 | `GET /bookings/{id}` | owner / FM | Details | 200 `Booking` |
| B4 | `POST /bookings/{id}/cancel` `{reason?}` | owner / FM (reason required) | Cancel before start (BR-010) | 200 `Booking` |
| B5 | `POST /bookings/{id}/check-in` `{}` | owner | Manual check-in (US-012), idempotent | 200 `Booking` |
| B6 | `POST /bookings/{id}/release` `{}` | owner / FM | Early release (US-013) | 200 `Booking` |
| D1 | `GET /devices` | FacilityManager | Device list with connection state (ITER-00 minimal FM view; precursor of US-010). **ITER-00 target for the US-002-AC4 403 test** (Employee → 403 `auth.forbidden`) | 200 `Device[]` sorted by `roomId`, then `deviceId` |

Planned in this major (added when FEAT-006/007 start; additive): `GET /ecopoints/me`, `POST /ecopoints/entries/{entryId}/appeal`, `GET /appeals?status=`, `POST /appeals/{id}/decision`, `GET /energy/savings`. Shapes defined before implementation as a contract revision (additive, v1).

## 2. Resources

```jsonc
// Me
{ "userId": "guid", "displayName": "Emma", "role": "Employee" | "FacilityManager" }

// Timers  (values in seconds)
{ "timeZone": "Europe/Vienna", "checkInLeadSeconds": 600, "gracePeriodSeconds": 60, "staleThresholdSeconds": 30,
  "overrides": ["gracePeriodSeconds"] }          // non-default values → UI shows "(demo setting)"

// Room
{ "roomId": "orion", "name": "Orion", "capacity": 6, "equipment": ["display"] }

// ScheduleItem  (title/booker only if caller is booker or FM, else omitted)
{ "bookingId": "guid?", "startUtc": "...", "endUtc": "...", "status": "Confirmed",
  "title": "Sprint review?", "bookerDisplayName": "Emma?" }

// Booking
{ "bookingId": "guid", "roomId": "orion", "startUtc": "...", "endUtc": "...",
  "effectiveEndUtc": "...", "attendees": 3, "title": "Sprint review",
  "status": "Confirmed" | "CheckedIn" | "Cancelled" | "AutoReleased" | "ReleasedEarly" | "Completed",
  "flags": ["UnconfirmedSensorUnknown"],          // may be empty
  "checkIn": { "atUtc": "...", "method": "Manual" | "Presence" } | null,
  "ghost": { "classification": "Verified" | "Unverified" | "Overturned", "evaluatedAtUtc": "..." } | null,
  "checkInWindow": { "opensAtUtc": "...", "graceExpiresAtUtc": "..." },
  "releaseRewardEligible": true | null,
  "cancelReason": "string?", "createdAtUtc": "..." }

// RoomStatusSnapshot
{ "generatedAtUtc": "...", "rooms": [ RoomStatus ] }

// RoomStatus  (identical shape to SignalR RoomStatusChanged payload)
{ "roomId": "orion", "name": "Orion", "capacity": 6, "sequence": 1287,
  "booking": { "now": "Free" | "Booked" | "CheckedIn", "currentUntilUtc": "...?", "nextStartUtc": "...?", "unconfirmed": false },
  "occupancy": { "state": "Occupied" | "Vacant" | "Unknown",
                 "unknownReason": "NoSensor" | "Stale" | "DeviceOffline" | null,
                 "evidenceClass": "SIMULATED" | "HW-PHYSICAL" | "HW-REMOTE" | null,
                 "lastUpdatedUtc": "...?", "receivedAtUtc": "...?" },
  "energy": { "mode": "Comfort" | "Eco", "commandState": "Pending" | "Acknowledged" | "Unconfirmed" } | null }

// Device  (D1; source: device registry + latest mqtt:status@v1 / any valid message)
{ "deviceId": "sim-orion-01", "roomId": "orion",
  "evidenceClass": "SIMULATED" | "HW-PHYSICAL" | "HW-REMOTE",   // from registry (ADR-0009), never from payload
  "connection": "Online" | "Offline" | "Unknown",
  "lastSeenUtc": "...?",                                         // backend receipt time of last valid message of any type; omitted if never seen
  "softwareVersion": "sim-0.1.0+presence@sim?" }                 // from last valid status/telemetry envelope; omitted if never seen
// connection rule (ITER-00, mqtt:status@v1 §2, BR-016; staleThreshold = SpacePulse:Timers:StaleThresholdSeconds, default 30):
//   Unknown  — no valid message received since backend start (retained status replay counts as "seen")
//   Offline  — last status state = offline (LWT or shutdown) OR now − lastSeenUtc > staleThreshold
//   Online   — otherwise
// Only active registry devices are listed; rooms without a device (Atlas) do not appear.

// OccupancyEvidence
{ "roomId": "orion", "fromUtc": "...", "toUtc": "...", "knownCoverage": 0.93,
  "intervals": [ { "fromUtc": "...", "toUtc": "...", "state": "Vacant", "evidenceClass": "SIMULATED" } ] }
```

## 3. Errors — RFC 9457 ProblemDetails

Body: `{ "type": "https://spacepulse.local/problems/<code>", "title", "status", "detail", "code": "<code>", "traceId", "errors"?: {field: [msg]} }`. `detail` is the user-facing message quoted in AC.

| HTTP | `code` | When | Rule / AC |
|---|---|---|---|
| 400 | `validation.failed` | Malformed body/query, non-UTC time, end ≤ start, title > 100 chars | US-003-AC3 |
| 400 | `booking.misaligned` | Start/end not on 15-min boundary | BR-003, US-004-AC6 |
| 400 | `booking.duration-out-of-range` | < 15 min or > 4 h — "Duration must be between 15 minutes and 4 hours" | BR-004 |
| 400 | `booking.outside-horizon` | Before current slot / > 14 d — "Bookings are possible up to 14 days ahead" | BR-005 |
| 400 | `booking.capacity-exceeded` | attendees > capacity — "Room capacity is {n}" | BR-008 |
| 401 | `auth.required` / `auth.invalid-credentials` | No/invalid session; wrong login | BR-002 |
| 403 | `auth.forbidden` | Not owner/FM | US-012-AC3, US-013-AC3, US-006-AC3 |
| 403 | `request.origin-invalid` | State-changing request or hub negotiate without matching `Origin` | ADR-0007 (F-03) |
| 415 | `request.json-required` | State-changing request without `Content-Type: application/json` | ADR-0007 (F-03) |
| 404 | `resource.not-found` | Unknown room/booking (also used for others' bookings on B3 to Employees) | — |
| 409 | `booking.room-conflict` | Room slot claimed — "Room already booked" | BR-006, US-005 |
| 409 | `booking.user-overlap` | User has overlapping active booking — "You already have a booking at this time" | BR-007 |
| 409 | `booking.limit-reached` | 5 active future bookings | BR-007 |
| 409 | `booking.invalid-state` | Cancel after start, release when not CheckedIn, check-in after release — `detail` e.g. "Booking was released" | BR-010, US-012-AC2, US-013-AC4 |
| 409 | `booking.check-in-not-open` | Before window — "Check-in opens at {local time}" | BR-011, US-012-AC2 |
| 409 | `booking.check-in-closed` | After grace expiry | BR-011 |
| 400 | `booking.cancel-reason-required` | FM cancels another user's booking without reason | BR-002 |
| 429 | `auth.rate-limited` | Login rate limit | ADR-0007 |
| 500 | `server.error` | Unhandled; no internals in `detail` | — |

Idempotency: B5 on an already `CheckedIn` booking returns 200 unchanged (US-012-AC5); B4/B6 on an already cancelled/released booking by the same actor return 200 unchanged; other terminal states → 409.

## 4. Health endpoints (operational, outside `/api/v1`)

Not part of the versioned API surface; anonymous; GET only; exempt from rate limiting; no cookie required.

| Path | Checks | 200 | 503 | Body |
|---|---|---|---|---|
| `GET /health/live` | none (process responds) | always when the process serves requests | — | `text/plain` `Healthy` |
| `GET /health/ready` | checks tagged `ready`: **`sqlite`** (open connection + `SELECT 1` on the app database) and **`mqtt`** (MQTTnet client connected **and** subscriptions acknowledged) | all checks Healthy | any check Unhealthy | `application/json` (below) |

`/health/ready` body (US-001-AC2 — names a database check and a broker check; `mqtt` is `Unhealthy` while the broker is stopped):
```json
{ "status": "Healthy" | "Unhealthy", "checks": { "sqlite": "Healthy" | "Unhealthy", "mqtt": "Healthy" | "Unhealthy" } }
```

Rules: ASP.NET Core health checks. Ready uses a **custom `ResponseWriter`** that emits exactly the shape above — only check names and status strings; **no** `description`, exception messages, durations, `data` or other internals. Live keeps the default plain-text writer. `Degraded` is not used (a check that would be Degraded reports `Unhealthy`). Status codes: Healthy → 200, Unhealthy → 503. Live uses `Predicate = _ => false`; ready uses `Predicate = c => c.Tags.Contains("ready")`. Exposure: backend port is internal only; **nginx proxies exactly `/health/live` and `/health/ready`** to the backend (plus `/api/` and `/hubs/`), so `http://localhost:8080/health/ready` is the "health page" for smoke scripts and humans. Compose `backend` healthcheck calls `/health/ready` inside the container network.

## 5. Verification
Integration tests per row of §3; concurrency test US-005-AC3 ([ADR-0004](../decisions/ADR-0004-sqlite-efcore-booking-integrity.md)); visibility tests BR-009 on R3/R4; OpenAPI diff in CI. D1: Employee → 403, anonymous → 401, FM → 200 with 6 seeded devices; connection-rule unit tests with `FakeTimeProvider` (30 s boundary, LWT → Offline). Health: ready returns 503 with `checks.mqtt = "Unhealthy"` when the broker is stopped / client disconnected, and 503 with `checks.sqlite = "Unhealthy"` when the DB file is unavailable; JSON snapshot test asserts no extra properties (no internals).

## 6. Change log
| Date | Change | Kind |
|---|---|---|
| 2026-11-27 | Initial proposal (INIT-T02) | — |
| 2026-11-27 | ITER-00-A1: added D1 `GET /devices` + `Device` resource; documented health endpoints (§4). | additive (v1) |
| 2026-11-27 | ITER-00-A1 c1: `/health/ready` body changed from plain text to JSON `{status, checks{sqlite, mqtt}}` (US-001-AC2); live unchanged. Not yet implemented — no consumer impact. | clarification (v1) |
