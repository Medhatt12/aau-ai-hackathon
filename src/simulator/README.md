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

## Install and test

```powershell
py -m venv src/simulator/.venv
src/simulator/.venv/Scripts/python -m pip install -e "src/simulator[dev]"
src/simulator/.venv/Scripts/python -m pytest src/simulator -q
cd src/simulator; .venv/Scripts/python -m ruff check .; .venv/Scripts/python -m ruff format --check .; .venv/Scripts/python -m mypy
```

(Linux/macOS: `.venv/bin/python`.)

## Run

```powershell
# Passwords come from the git-ignored .env (same variable names the broker uses). Never commit them.
$env:MQTT_DEVICE_PASSWORD_SIM_ORION_01 = "..."   # ... one per device; startup fails fast if any are missing
src/simulator/.venv/Scripts/spacepulse-sim          # or: python -m spacepulse_simulator
$env:SIM_SCENARIO = "ghost-booking"; src/simulator/.venv/Scripts/spacepulse-sim   # scripted demo scenario
```

| Variable | Default | Notes |
|---|---|---|
| `SIM_MQTT_HOST` / `SIM_MQTT_PORT` | `localhost` / `1883` | |
| `MQTT_DEVICE_PASSWORD_<DEVICEID upper snake>` | — (required) | e.g. `MQTT_DEVICE_PASSWORD_SIM_ORION_01`; never logged |
| `SIM_HEARTBEAT_SECONDS` | `5` | 1–10; values > 10 are rejected (backend liveness: offline after 30 s) |
| `SIM_TELEMETRY_SECONDS` | `5` | 1–10; values > 10 are rejected (contract: telemetry at least every 10 s; default leaves headroom) |
| `SIM_SEED` | `42` | seeds sensor values; reported in `status.sim.seed` |
| `SIM_SCENARIO` | — (unset) | **bundled scenario name**, e.g. `ghost-booking` or `baseline-6-rooms`. Must match `^[a-z0-9-]{1,40}$` and resolve to `<scenario dir>/<name>.json`; paths, `..`, extensions or unknown names exit with code `2` (SR-OCC-09). The file's `scenario` field must equal the name. **Takes precedence over `SIM_CONFIG`.** Compose default (devops): `ghost-booking`. |
| `SIM_SCENARIO_DIR` | `src/simulator/scenarios` (source tree), else `./scenarios` (container: `/app/scenarios`) | operator setting; where `SIM_SCENARIO` names are looked up |
| `SIM_CONFIG` | `scenarios/baseline-6-rooms.json` | path to a scenario file, used only when `SIM_SCENARIO` is unset; relative paths are resolved from the CWD first, then from `src/simulator/` |
| `SIM_SCHEMA_DIR` | `<repo>/docs/architecture/contracts/schemas` | the container sets `/app/schemas` |
| `SIM_HEALTH_FILE` | `<tempdir>/spacepulse-sim.heartbeat` | `/tmp/spacepulse-sim.heartbeat` on Linux |
| `SIM_LOG_LEVEL` | `INFO` | |

Exit codes: `0` for a normal stop, `2` for a configuration error.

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
  runner.py    schedules (tick), health file, graceful shutdown
  script.py    scenario script player (T0, timed steps, repeat/hold)
  health.py    container health probe
  __main__.py  CLI entry point (spacepulse-sim), SIGINT/SIGTERM handling
tests/         pytest: contract fixtures, generated payloads, runner with a fake MQTT client, health,
               scenario scripts with a fake clock (test_script.py)
```
