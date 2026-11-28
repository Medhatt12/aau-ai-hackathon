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
```

(Linux/macOS: `.venv/bin/python`.)

## Run

```powershell
# Passwords come from the git-ignored .env (same variable names the broker uses). Never commit them.
$env:MQTT_DEVICE_PASSWORD_SIM_ORION_01 = "..."   # ... one per device; startup fails fast if any are missing
src/simulator/.venv/Scripts/spacepulse-sim          # or: python -m spacepulse_simulator
```

| Variable | Default | Notes |
|---|---|---|
| `SIM_MQTT_HOST` / `SIM_MQTT_PORT` | `localhost` / `1883` | |
| `MQTT_DEVICE_PASSWORD_<DEVICEID upper snake>` | — (required) | e.g. `MQTT_DEVICE_PASSWORD_SIM_ORION_01`; never logged |
| `SIM_HEARTBEAT_SECONDS` | `5` | 1–10; values > 10 are rejected (backend liveness: offline after 30 s) |
| `SIM_TELEMETRY_SECONDS` | `5` | 1–10; values > 10 are rejected (contract: telemetry at least every 10 s; default leaves headroom) |
| `SIM_SEED` | `42` | seeds sensor values; reported in `status.sim.seed` |
| `SIM_CONFIG` | `scenarios/baseline-6-rooms.json` | relative paths are resolved from the CWD first, then from `src/simulator/` |
| `SIM_SCHEMA_DIR` | `<repo>/docs/architecture/contracts/schemas` | the container sets `/app/schemas` |
| `SIM_HEALTH_FILE` | `<tempdir>/spacepulse-sim.heartbeat` | `/tmp/spacepulse-sim.heartbeat` on Linux |
| `SIM_LOG_LEVEL` | `INFO` | |

Exit codes: `0` for a normal stop, `2` for a configuration error.

## Health check (containers)

After each heartbeat round in which **all** devices published, the process touches `SIM_HEALTH_FILE`.
`python -m spacepulse_simulator.health` exits `0` if the file is less than 30 s old, and `1` otherwise. While the broker is down or credentials are wrong, the container therefore becomes unhealthy.

## Scenario file

`scenarios/baseline-6-rooms.json` contains:

- `scenario`: the name, reported as `sim.scenario`.
- `orgId` and `softwareVersion`.
- `devices[]` with `deviceId`, `roomId`, `capabilities` and `occupiedProbability`.

Only `sim-*` device IDs are accepted. Deterministic step scenarios (ghost booking, offline steps) and commands/acks are out of scope for ITER-00. They are planned for ITER-02.

## Layout

```
src/spacepulse_simulator/
  config.py    env + scenario loading, validation (fail fast)
  payloads.py  topics, envelope/seq/bootId, LWT, schema validator
  sensors.py   seeded derived-only sensor model
  device.py    one paho-mqtt 2.x client per device (LWT, connect, heartbeat, telemetry, shutdown)
  runner.py    schedules, health file, graceful shutdown
  health.py    container health probe
  __main__.py  CLI entry point (spacepulse-sim), SIGINT/SIGTERM handling
tests/         pytest: contract fixtures, generated payloads, runner with a fake MQTT client, health
```
