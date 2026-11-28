# SpacePulse — Canonical Demo Seed Data

| Field | Value |
|---|---|
| Owner | architect (canonical list); consumers: dotnet-developer (backend seed), iot-engineer (simulator config, scenarios), devops-engineer (Mosquitto passwd/ACL generation, `.env.example`) |
| Status | Accepted for ITER-00 (ITER-00-A1, 2026-11-27) |
| Version | 1 |
| Related | [contracts/README.md](contracts/README.md), [mqtt-status-v1](contracts/mqtt-status-v1.md), [mqtt-telemetry-v1](contracts/mqtt-telemetry-v1.md), [ADR-0007](decisions/ADR-0007-demo-authentication.md), [ADR-0009](decisions/ADR-0009-simulator-first-class-device-source.md) |

This file is the **single source of truth** for seeded organization, rooms and device registry. Backend seed code, simulator scenario files and Mosquitto credential generation must use exactly these IDs. Changing a row = edit here first, notify consumers via the orchestrator.

## 1. Organization

| Key | Value |
|---|---|
| `OrganizationId` | single seeded GUID (DEC-003; value chosen by backend, not exposed on the wire) |
| MQTT `orgId` topic segment | `aau` |
| Time zone | `Europe/Vienna` |

## 2. Rooms (Rooms module, table prefix `room_`)

Seeded at startup if absent (idempotent upsert by `roomId`). Names/capacities used in AC are binding (FEAT-002: Orion 6, Vega 4, Lyra 12; FEAT-003 US-008-AC6: Atlas without device; UX: Vega has no screen).

| `roomId` | Name | Capacity | Equipment | Device |
|---|---|---|---|---|
| `orion` | Orion | 6 | `display` | `sim-orion-01` |
| `vega` | Vega | 4 | — (no screen) | `sim-vega-01` |
| `lyra` | Lyra | 12 | `display`, `video-conference` | `sim-lyra-01` |
| `nova` | Nova | 2 | — | `sim-nova-01` |
| `polaris` | Polaris | 8 | `display`, `whiteboard` | `sim-polaris-01` |
| `cygnus` | Cygnus | 10 | `display`, `video-conference`, `whiteboard` | `sim-cygnus-01` |
| `atlas` | Atlas | 4 | `whiteboard` | **none** → occupancy permanently `Unknown`/`NoSensor` (US-008-AC6) |

= **7 rooms, 6 simulated devices** (accepted 2026-11-27, ITER-00-A1 c1; ITER-00 goal reads "≥ 6 rooms") (satisfies FEAT-001 "≥ 6 seeded rooms", US-007-AC1 "≥ 6 rooms" simulated, simulator scenario `baseline-6-rooms` "6 devices … Atlas without device"). Equipment values are lowercase kebab-case strings; the SPA displays them, no logic depends on them in the MVP.

## 3. Device registry (DeviceIntegration module, table prefix `device_`)

| `deviceId` | `roomId` | Expected `source` | Evidence class | Active |
|---|---|---|---|---|
| `sim-orion-01` | `orion` | `simulated` | `SIMULATED` | yes |
| `sim-vega-01` | `vega` | `simulated` | `SIMULATED` | yes |
| `sim-lyra-01` | `lyra` | `simulated` | `SIMULATED` | yes |
| `sim-nova-01` | `nova` | `simulated` | `SIMULATED` | yes |
| `sim-polaris-01` | `polaris` | `simulated` | `SIMULATED` | yes |
| `sim-cygnus-01` | `cygnus` | `simulated` | `SIMULATED` | yes |

Rules:
- Device ID pattern `sim-<roomId>-<nn>` (matches `mqtt:status@v1` / `mqtt:telemetry@v1` examples and fixtures, e.g. `sim-orion-01`). Physical kits use `pse84-<roomId>-<nn>`; they are **not** seeded in ITER-00 and are added (with evidence `HW-PHYSICAL` or `HW-REMOTE`) when FEAT-008 starts. Re-assigning a room from a simulated to a physical device = set the sim row `active = false` and add the physical row (one active device per room).
- Unknown or inactive device IDs are discarded by the adapter (BR-017).

## 4. MQTT topics and credentials

| Item | Value |
|---|---|
| Topic prefix (confirmed) | `spacepulse/v1/aau/devices/{deviceId}/{telemetry\|status\|cmd\|ack}` |
| Device MQTT username | = `deviceId` (ACL `%u`, security-boundaries §2) |
| Simulator connections | **one MQTT client connection per simulated device** (own username, own Last Will) — required for per-device LWT and `%u` ACL |
| Backend MQTT username | `spacepulse-backend` |
| Broker health username | `spacepulse-health` |
| Passwords | Never in the repo. Supplied via `.env` (git-ignored); `.env.example` lists the variable names with empty values. Exact env-variable names are defined by devops-engineer in `.env.example` and must cover every username above (one password per device). |

## 5. Demo users (reference)

Defined by ADR-0007 / US-002-AC1, credentials from env `SpacePulse:DemoUsers:{i}:{Email,DisplayName,Role,Password}`:

| DisplayName | Role |
|---|---|
| Emma | Employee |
| Ben | Employee |
| Felix | FacilityManager |

Emails are configuration, not contract; `.env.example` proposes `emma@spacepulse.local`, `ben@spacepulse.local`, `felix@spacepulse.local`.
