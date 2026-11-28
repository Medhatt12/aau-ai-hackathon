# MQTT contract fixtures (v1)

Shared payload fixtures for `mqtt:telemetry@v1`, `mqtt:status@v1`, `mqtt:command@v1` and `mqtt:ack@v1`.
Used by backend ingress tests (.NET), simulator tests (Python) and firmware checks so physical and simulated
devices are validated against the same examples. Schemas: [`../schemas/`](../schemas/).

Naming: `mqtt-<contract>-v1-valid-<name>.json` / `mqtt-<contract>-v1-invalid-<id>-<name>.json|.txt` (`.txt` = not valid JSON on purpose).

Expected values:

- **valid** — must pass the JSON Schema and all backend ingress rules (given the default test context below).
- **invalid-schema** — must fail JSON Schema validation of the payload alone.
- **invalid-backend-rule** — payload is schema-valid (or not JSON at all); rejection needs topic, registry, clock or
  command-tracker context ⇒ **backend test** (or device/simulator test for commands), not a schema test.

Default test context: `orgId` = `aau`, topic `{deviceId}` = `sim-orion-01` for `sim-*` fixtures and `pse84-orion-01`
for physical fixtures; registry: `sim-orion-01` → room `orion`, evidence `SIMULATED`; `pse84-orion-01` → room `orion`,
evidence `HW-PHYSICAL` (or `HW-REMOTE` for Infineon Live Lab boards, ADR-0009); issued command
`5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c` to `sim-orion-01`.

| File | Contract | Expected | Rule / case | Notes |
|---|---|---|---|---|
| `mqtt-telemetry-v1-valid-sim-occupancy-sound.json` | `mqtt:telemetry@v1` | valid | §6 example 1 | |
| `mqtt-telemetry-v1-valid-physical-presence.json` | `mqtt:telemetry@v1` | valid | §6 example 2 | illustrative until a HW capture replaces it |
| `mqtt-telemetry-v1-valid-sim-item.json` | `mqtt:telemetry@v1` | valid | §6 example 3 | |
| `mqtt-telemetry-v1-valid-sim-occupancy-unknown-unsynced.json` | `mqtt:telemetry@v1` | valid | §4 step 7, BR-016 | `unknown` ⇒ room `Unknown` immediately; `timeSynced:false` ⇒ `eventTime = receivedAt` |
| `mqtt-telemetry-v1-invalid-i01-source-prefix-mismatch.json` | `mqtt:telemetry@v1` | invalid-schema | I-01 | `source`/`sim-` prefix |
| `mqtt-telemetry-v1-invalid-i02-raw-audio-field.json` | `mqtt:telemetry@v1` | invalid-schema | I-02 | additionalProperties, BR-030 |
| `mqtt-telemetry-v1-invalid-i03-occupancy-state-free.json` | `mqtt:telemetry@v1` | invalid-schema | I-03 | |
| `mqtt-telemetry-v1-invalid-i04-no-body.json` | `mqtt:telemetry@v1` | invalid-schema | I-04 | |
| `mqtt-telemetry-v1-invalid-i05-devicetime-offset.json` | `mqtt:telemetry@v1` | invalid-schema | I-05 | |
| `mqtt-telemetry-v1-invalid-i06-truncated.txt` | `mqtt:telemetry@v1` | invalid-backend-rule | I-06 `malformed` | **backend test** (JSON parse fails before schema) |
| `mqtt-telemetry-v1-invalid-i09-room-mismatch.json` | `mqtt:telemetry@v1` | invalid-backend-rule | I-09 `room_mismatch` | **backend test** (registry) |
| `mqtt-telemetry-v1-invalid-i11-people-band.json` | `mqtt:telemetry@v1` | invalid-schema | I-11 | BR-017 v2 |
| `mqtt-telemetry-v1-invalid-i12-source-registry-mismatch.json` | `mqtt:telemetry@v1` | invalid-backend-rule | I-12 `source_mismatch` | **backend test**: registry entry for the device has evidence class `SIMULATED` while payload says `physical` |
| `mqtt-status-v1-valid-sim-online-connect.json` | `mqtt:status@v1` | valid | §5 example 1 | |
| `mqtt-status-v1-valid-sim-offline-lwt.json` | `mqtt:status@v1` | valid | §5 example 2 | LWT, `seq` 0 |
| `mqtt-status-v1-valid-physical-heartbeat.json` | `mqtt:status@v1` | valid | §5 example 3 | illustrative |
| `mqtt-status-v1-invalid-s01-online-no-capabilities.json` | `mqtt:status@v1` | invalid-schema | S-01 | |
| `mqtt-status-v1-invalid-s02-offline-reason-heartbeat.json` | `mqtt:status@v1` | invalid-schema | S-02 | |
| `mqtt-status-v1-invalid-s03-physical-with-sim.json` | `mqtt:status@v1` | invalid-schema | S-03 | |
| `mqtt-status-v1-invalid-s04-online-seq-zero.json` | `mqtt:status@v1` | invalid-schema | S-04 | |
| `mqtt-status-v1-invalid-s05-indicator-mode-off.json` | `mqtt:status@v1` | invalid-schema | S-05 | |
| `mqtt-command-v1-valid-first-attempt.json` | `mqtt:command@v1` | valid | §7 example 1 | |
| `mqtt-command-v1-valid-retry-same-commandid.json` | `mqtt:command@v1` | valid | §7 example 2 | same `commandId`, `attempt` 2 ⇒ device must not re-execute (dedup) |
| `mqtt-command-v1-valid-resync-comfort-physical.json` | `mqtt:command@v1` | valid | §4 Resync | topic device `pse84-orion-01` |
| `mqtt-command-v1-invalid-c01-mode-off.json` | `mqtt:command@v1` | invalid-schema | C-01 | device ack `rejected`/`invalid_command` |
| `mqtt-command-v1-invalid-c02-type-setrelay.json` | `mqtt:command@v1` | invalid-schema | C-02 | BR-025; ack `rejected`/`invalid_command` |
| `mqtt-command-v1-invalid-c03-wrong-device.json` | `mqtt:command@v1` | invalid-backend-rule | C-03 `wrong_device` | **device/simulator test**: delivered on topic of `sim-orion-01`, payload `sim-lyra-01` |
| `mqtt-command-v1-invalid-c04-expired.json` | `mqtt:command@v1` | invalid-backend-rule | C-04 `expired` | **device/simulator test**: synced clock at `2026-11-27T13:10:00Z` (> `expiresAt`) ⇒ ack `expired`, not executed |
| `mqtt-command-v1-invalid-c05-non-json.txt` | `mqtt:command@v1` | invalid-backend-rule | C-05 | **device/simulator test**: not JSON ⇒ drop + local counter, no ack |
| `mqtt-ack-v1-valid-sim-completed.json` | `mqtt:ack@v1` | valid | §5 example 1 | |
| `mqtt-ack-v1-valid-sim-duplicate-reack.json` | `mqtt:ack@v1` | valid | §5 example 2 | idempotent: no state change after first `completed` |
| `mqtt-ack-v1-valid-physical-expired.json` | `mqtt:ack@v1` | valid | §5 example 3 | illustrative |
| `mqtt-ack-v1-invalid-a01-failed-no-reason.json` | `mqtt:ack@v1` | invalid-schema | A-01 | |
| `mqtt-ack-v1-invalid-a02-completed-no-indicatormode.json` | `mqtt:ack@v1` | invalid-schema | A-02 | |
| `mqtt-ack-v1-invalid-a03-result-ok.json` | `mqtt:ack@v1` | invalid-schema | A-03 | |
| `mqtt-ack-v1-invalid-a04-unknown-command.json` | `mqtt:ack@v1` | invalid-backend-rule | A-04 `unknown_command` | **backend test** (command tracker) |
| `mqtt-ack-v1-invalid-a05-identity-mismatch.json` | `mqtt:ack@v1` | invalid-backend-rule | A-05 `identity` | **backend test**: received on topic of `sim-orion-01`, payload `sim-lyra-01` |

Cases without a single-payload fixture (need sequences or generated input; covered by backend tests):
telemetry I-07 `duplicate` (send a valid fixture twice), I-08 `out_of_order` (`seq` 41 after 42), I-10 `oversize` (generated 3 KB body).

Schema-vs-fixture validation: run by the T02/T04 test suites (not by this folder).
