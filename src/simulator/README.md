# SpacePulse device simulator (`spacepulse_simulator`)

Simulates the six seeded rooms' presence devices (`sim-orion-01`, `sim-vega-01`, `sim-lyra-01`,
`sim-nova-01`, `sim-polaris-01`, `sim-cygnus-01`). It uses the **same MQTT contract as physical devices**:

| Contract | Topic | QoS | Retain |
|---|---|---|---|
| [`mqtt:status@v1`](../../docs/architecture/contracts/mqtt-status-v1.md) | `spacepulse/v1/aau/devices/{deviceId}/status` | 1 | true |
| [`mqtt:telemetry@v1`](../../docs/architecture/contracts/mqtt-telemetry-v1.md) | `spacepulse/v1/aau/devices/{deviceId}/telemetry` | 1 | false |

- **One MQTT connection per device**. The username is the `deviceId`, and each device has its own Last Will. MQTT 3.1.1, keep-alive 15 s, `reconnect_delay_set(1, 30)`.
- Lifecycle:
  - At CONNECT, the device registers an LWT: `offline`/`lwt`, `seq` 0, retained.
  - On CONNACK it publishes a retained `online`/`connect` status.
  - It sends a retained `online`/`heartbeat` every `SIM_HEARTBEAT_SECONDS`.
  - It sends telemetry (`occupancy` + `sound` + `item`) every `SIM_TELEMETRY_SECONDS`.
  - On SIGINT/SIGTERM it publishes a retained `offline`/`shutdown` status, then disconnects cleanly, so the broker does not send the LWT.
- Each process start gets a new `bootId` (UUIDv4). `seq` is one counter shared by status and telemetry. It starts at 1 and strictly increases per `bootId`, and it keeps counting across reconnects.
- All data is labelled as simulated:
  - `deviceId` starts with `sim-`.
  - `source` is `"simulated"`.
  - Online status carries `sim: {scenario, seed}`.
- Every payload is checked against the contract JSON Schema (`docs/architecture/contracts/schemas/`) before it is published. A payload that fails is logged and skipped.
- Sensor values come from a seeded random walk per device (`random.Random(f"{seed}:{deviceId}")`). The values only describe results: there is no raw audio or people count. `messageId` and `bootId` are always random, so restarts never collide in backend dedup or ordering.
- **Default since FEAT-014: manual mode.** A local control panel (`http://localhost:8090`) sets every room's signals by hand ([Manual mode](#manual-mode-control-panel-feat-014)). Scripted scenarios are still available: set `SIM_SCENARIO`.

## Configuration

Setup, start/stop and demo run steps are kept out of the repository (local, git-ignored documentation).

| Variable | Default | Notes |
|---|---|---|
| `SIM_MODE` | `manual` | `manual` (control panel) or `scenario` (legacy `SIM_CONFIG` random walk / script). Ignored when `SIM_SCENARIO` is set. Any other value exits with code `2`. |
| `CAMERA_BRIDGE_TOKEN` | — (unset) | manual mode only. Enables `POST /api/camera/{roomId}` for the [demo camera bridge](../../tools/camera-bridge/README.md). It must be at least 32 characters and not a placeholder; otherwise the camera endpoint answers `503`. Never logged or shown. |
| `SIM_PANEL_BIND` | `127.0.0.1` | manual mode only. Panel listen address; allowed: `127.0.0.1`, `0.0.0.0`, `::1`, `localhost`. Any other value exits with code `2` (fail closed). The container sets `0.0.0.0`. The port is fixed at `8090`. |
| `SIM_MQTT_HOST` / `SIM_MQTT_PORT` | `localhost` / `1883` | |
| `MQTT_DEVICE_PASSWORD_<DEVICEID upper snake>` | — (required) | e.g. `MQTT_DEVICE_PASSWORD_SIM_ORION_01`; never logged |
| `SIM_HEARTBEAT_SECONDS` | `5` | 1–10; values > 10 are rejected (backend liveness: offline after 30 s) |
| `SIM_TELEMETRY_SECONDS` | `5` | 1–10; values > 10 are rejected (contract: telemetry at least every 10 s; default leaves headroom) |
| `SIM_SEED` | `42` | seeds sensor values; reported in `status.sim.seed` |
| `SIM_SCENARIO` | — (unset) | **bundled scenario name**, e.g. `ghost-booking` or `baseline-6-rooms`. Must match `^[a-z0-9-]{1,40}$` and resolve to `<scenario dir>/<name>.json`; paths, `..`, extensions or unknown names exit with code `2` (SR-OCC-09). The file's `scenario` field must equal the name. **Takes precedence over `SIM_CONFIG` and `SIM_MODE`** (scenario mode, no panel). Optional since FEAT-014. Compose default (devops): empty, so manual mode is used. |
| `SIM_SCENARIO_DIR` | `src/simulator/scenarios` (source tree), else `./scenarios` (container: `/app/scenarios`) | operator setting; where `SIM_SCENARIO` names are looked up |
| `SIM_CONFIG` | `scenarios/baseline-6-rooms.json` | path to a scenario file, used only when `SIM_SCENARIO` is unset. Relative paths are resolved from the CWD first, then from `src/simulator/`. In manual mode only its **device list** is used (`occupiedProbability` and `script` are ignored). |
| `SIM_SCHEMA_DIR` | `<repo>/docs/architecture/contracts/schemas` | the container sets `/app/schemas` |
| `SIM_HEALTH_FILE` | `<tempdir>/spacepulse-sim.heartbeat` | `/tmp/spacepulse-sim.heartbeat` on Linux |
| `SIM_LOG_LEVEL` | `INFO` | |

Exit codes: `0` for a normal stop, `2` for a configuration error.

## Manual mode: control panel (FEAT-014)

The panel is selected when `SIM_SCENARIO` is empty and `SIM_MODE` is `manual` (the default). The simulator then serves a small **SIMULATED demo control panel** on port **8090**. It uses the Python stdlib `http.server` and needs no extra dependency. A **native run listens on `127.0.0.1:8090` only** (loopback, default). The container image sets `SIM_PANEL_BIND=0.0.0.0` so the panel is reachable inside the container network, and Compose publishes it **only** on `127.0.0.1:8090` of the host.

- **One card per device-fed room** (6; Atlas has no device). Each card has these controls:
  - Input source: Manual | Camera (demo, BR-030a)
  - Occupancy: Occupied | Vacant | Unknown
  - Noise: on/off, and a slider from 20 to 130 dBA
  - Device: Online | Offline (graceful) | Offline (silent)
  - A live readout of the last published message: state, confidence, noise, seq and publish time
- **Defaults at every start** (PO-DEC-ITER03-5): Manual, Vacant, noise on at 35 dBA (`calibrated: false`), Online. The state is kept in memory only.
- **Publishing:** the devices, topics, QoS, credentials and schemas are the same as in scenario mode. Online status carries `sim.scenario = "manual-panel"`. Heartbeat and telemetry are sent every 5 s, and any panel change is published within **1 s**. Only the simulator main loop publishes; the HTTP threads only change the in-memory state.
  - The telemetry body contains `occupancy` (manual confidence 0.95; `unknown` has confidence 0). It contains `sound` only while noise is on. It never contains `item`.
- **Offline (graceful):** the device publishes a retained `offline`/`shutdown` status, then disconnects.
- **Offline (silent):** the device stays connected and publishes nothing (the backend marks it stale after 30 s).
- **Online:** the device keeps the same `bootId`, `seq` keeps counting, and it publishes telemetry immediately. Offline devices are left out of the container health check.
- **Camera source:** the room publishes `unknown` until the first valid camera signal arrives, and again whenever no valid signal has arrived for **more than 15 s**. Rejected requests do not count as signals. Switching back to Manual restores the manual value. See the [camera bridge README](../../tools/camera-bridge/README.md) (BR-030a notice, privacy).

| Route | Purpose |
|---|---|
| `GET /` (+ `/panel.js`, `/panel.css`) | static page (fixed in-package map, no inline script, DOM `textContent` only) |
| `GET /api/rooms` | `{simulated, cameraEnabled, cameraTimeoutSeconds, rooms[]}`. Each room has `roomId`, `deviceId`, `source`, `occupancy`, `noiseEnabled`, `noiseDbA`, `device`, `effectiveState`, `effectiveConfidence`, `camera`, and `last` (the readout) |
| `POST /api/rooms/{roomId}` | partial update. It accepts only these keys: `source` (`manual`/`camera`), `occupancy` (`occupied`/`vacant`/`unknown`), `noiseEnabled` (bool), `noiseDbA` (finite number 20–130), `device` (`online`/`offline_graceful`/`offline_silent`) |
| `POST /api/camera/{roomId}` | body exactly `{"state": "occupied"/"vacant", "confidence": 0..1}`, header `Authorization: Bearer <CAMERA_BRIDGE_TOKEN>`. Answers: `401` missing or wrong token, `503` token not configured, `409` room not in Camera mode, `429` more than about 10 requests/s |

Request hygiene (security-requirements §8b, SR-PNL-01…09):

- **Every request** must have `Host` exactly `localhost:8090` or `127.0.0.1:8090`; otherwise it gets `403`.
- **A POST** needs all of the following:
  - `Content-Type: application/json`; otherwise `415`.
  - `Origin` exactly `http://localhost:8090` or `http://127.0.0.1:8090`; otherwise `403`. The camera endpoint may omit `Origin`.
  - A `Content-Length` header (`411` if missing) of at most 1 KB (`413` if larger).
  - Only the allowed keys (`400` for extra keys, `NaN`/`Infinity` or booleans as numbers).
- Other methods, and `GET` on control URLs, get `405`. There are no CORS headers.
- Every response carries a strict CSP, `X-Frame-Options: DENY`, `nosniff`, `no-referrer` and `no-store`.
- The access log records only method, path, status and duration. A panel error never stops heartbeats or the health file.

## Simulated Eco/Comfort indicator (FEAT-007)

Every simulated device has an **in-memory** indicator (no real actuation, BR-025) that boots in
`comfort`. It implements the device side of `mqtt:command@v1` §5 / `mqtt:ack@v1`
(`src/spacepulse_simulator/indicator.py`):

- On every connect the device subscribes to its own `spacepulse/v1/{orgId}/devices/{deviceId}/cmd`
  (QoS 1) **before** publishing `online/connect`.
- `setIndicatorMode` is handled on the MQTT network thread: valid ⇒ mode set, ack `completed` with
  `indicatorMode` on `.../ack` (QoS 1, not retained), then a retained status `reason: change`.
  Every status (`connect`/`heartbeat`/`change`) carries the current `indicatorMode`.
- Schema-invalid with a UUID `commandId` ⇒ `rejected/invalid_command`; other `deviceId` ⇒
  `rejected/wrong_device`; `expiresAt ≤ issuedAt` ⇒ `rejected/invalid_command`; past `expiresAt` ⇒
  `expired/expired` (not executed); non-JSON/unattributable ⇒ dropped and counted.
- The last 16 `commandId`s are remembered: a repeated `commandId` re-publishes the stored ack with
  `duplicate: true` (new `messageId`/`seq`, attempt of the received copy) and is never re-executed.
- Offline in the panel or script (graceful or silent) ⇒ commands are neither executed nor acked
  nor remembered. A simulated reboot (`go_online(reboot=True)`) returns to `comfort`.
- The panel card shows **"Indicator: Eco (SIMULATED)"** / "Indicator: Comfort (SIMULATED)"
  (`GET /api/rooms` → `rooms[].indicator`). It is read-only: only backend commands change it.
  Scenario mode logs `device=… indicator=eco commandId=… result=…` instead.

## Health check (containers)

After each heartbeat round in which **all** devices published, the process touches `SIM_HEALTH_FILE`.
`python -m spacepulse_simulator.health` exits `0` if the file is less than 30 s old, and `1` otherwise. While the broker is down or credentials are wrong, the container therefore becomes unhealthy.
Devices that a scenario script has put offline on purpose (`device-offline`) are left out of this check, so the container stays healthy during the demo outage.

## Scenario files

A scenario file (`scenarios/*.json`) contains:

- `scenario`: the name, reported as `sim.scenario` (`^[a-z0-9][a-z0-9-]{0,47}$`).
- `description` (optional), `orgId` and `softwareVersion`.
- `devices[]` with `deviceId`, `roomId`, `capabilities`, `occupiedProbability` (random mode) and `initialOccupancy` (scripted mode: `occupied` | `vacant` | `unknown`, default `vacant`).
- `script` (optional, ARCH-DEC-ITER02-17): timed per-room steps. When present, random occupancy is **off** for every device.

Only `sim-*` device IDs are accepted. Unknown keys are rejected at every level, so a scenario cannot carry credentials, backend timers or extra identity fields. Passwords come only from the environment.

| Scenario | Purpose |
|---|---|
| `baseline-6-rooms` | seeded random occupancy for the six rooms (no script) |
| `ghost-booking` | ITER-02 demo script (below) |

### `script`

```jsonc
"script": {
  "durationSeconds": 720,          // 1..86400; every "at" must be within 0..durationSeconds
  "repeat": true,                  // true: restart offsets after durationSeconds; false (default): hold the last state
  "steps": [
    { "at": 0,   "room": "lyra",    "action": "occupancy", "state": "occupied" },   // occupied | vacant | unknown
    { "at": 120, "room": "polaris", "action": "device-offline", "mode": "graceful" }, // graceful (default) | silent
    { "at": 330, "room": "polaris", "action": "device-online" }                       // optional "reboot": true
  ]
}
```

- **T0** is the moment all devices are first connected (monotonic clock). A step runs at `T0 + cycle × durationSeconds + at`. Steps are sorted by (`at`, file order), so every run executes the same steps in the same order (US-007-AC3).
- `room` must match exactly one device. Validation happens at load time (exit code `2`): offline/online must alternate per device, `reboot` needs a preceding `graceful` offline, and a `repeat` script must end with every device online.
- `occupancy`: the device's occupancy is pinned to `state`. **One telemetry message is published immediately**, and periodic telemetry keeps that state. `unknown` is sent with `confidence: 0`.
- `device-offline` (US-007-AC4): **no message at all** from that device until its `device-online` step. Other devices are not affected.
  - `graceful` (default): the device publishes a retained `offline`/`shutdown` status, then sends DISCONNECT. The broker therefore does not fire the LWT, and the backend sees the device offline immediately.
  - `silent`: the MQTT session stays open (only keep-alive pings, so no LWT) and nothing is published. The backend sees stale occupancy and an offline device after 30 s.
- `device-online`: `graceful` reconnects; the LWT is registered again before CONNECT, and the device publishes a retained `online`/`connect` status on CONNACK. `silent` resumes with a retained `online`/`heartbeat` status. The device keeps the **same `bootId`** and `seq` keeps counting (network-outage semantics), so the backend does not treat it as a reboot. `"reboot": true` (graceful only) starts a new `bootId`, and `seq` restarts at 1.
- Each executed step logs one INFO line: `scenario step t=+120.0s room=polaris action=device-offline mode=graceful cycle=0 elapsed=+120.0s`. `t` is the scripted offset and `elapsed` is the actual time since T0.
- Every payload still passes the contract JSON Schema check before it is published. Topics, QoS, retain and the `sim` labelling are unchanged.

### `ghost-booking` timeline (720 s cycle, `repeat: true`)

| Offset (s) | Room | Step |
|---|---|---|
| 0 | orion, vega, polaris | occupancy `vacant` |
| 0 | nova, cygnus, lyra | occupancy `occupied` |
| 45, 135, 225, 315, 405, 495, 585, 675 | lyra | occupancy `vacant` |
| 90, 180, 270, 360, 450, 540, 630 | lyra | occupancy `occupied` |
| 120 | polaris | `device-offline` (graceful) |
| 330 | polaris | `device-online` (same `bootId`) |
| 360 | cygnus | occupancy `vacant` |

- Orion and Vega are `vacant` for the whole run. Nova is `occupied` for the whole run.
- Polaris is offline from **T0 + 120 s to T0 + 330 s** in every cycle (210 s).
- Lyra toggles every 45 s, including across the loop restart (675 s `vacant` → 720 s = 0 s `occupied`).
- After 720 s the offsets **restart** (cycle *k* runs at `T0 + 720·k + at`). No device reconnects or reboots at the loop boundary, so **boot IDs never change** while the process runs. A restarted simulator process gets new boot IDs, and the backend treats that as a reboot (design R9).
- Next Polaris windows: `T0 + 840…1050 s`, `T0 + 1560…1770 s`, and so on. T0 is logged as `scenario script started T0` (the first `scenario step t=+0.0s` line).

Commands/acks are still out of scope.

## Layout

```
src/spacepulse_simulator/
  config.py    env + scenario loading, validation (fail fast)
  payloads.py  topics, envelope/seq/bootId, LWT, schema validator
  sensors.py   seeded derived-only sensor model
  device.py    one paho-mqtt 2.x client per device (LWT, connect, heartbeat, telemetry, shutdown)
  runner.py    schedules (tick), health file, graceful shutdown, manual-mode publish-on-change
  script.py    scenario script player (T0, timed steps, repeat/hold)
  panel_state.py  FEAT-014 in-memory panel state (lock + change event) and PanelSensor
  panel.py     FEAT-014 control panel HTTP server (stdlib ThreadingHTTPServer, validation, camera endpoint)
  panel_index.html, panel.js, panel.css  panel static assets (package data)
  health.py    container health probe
  __main__.py  CLI entry point (spacepulse-sim), SIGINT/SIGTERM handling, starts the panel in manual mode
tests/         pytest: contract fixtures, generated payloads, runner with a fake MQTT client, health,
               scenario scripts with a fake clock (test_script.py), manual mode (test_manual_mode.py),
               panel HTTP/security checks (test_panel.py)
```
