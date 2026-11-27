---
name: sensor-integration
description: Procedure for turning a physical sensor into trustworthy telemetry - verify the sensor on the kit, use the official driver library, choose sampling rate and resolution, calibrate, filter/debounce with hysteresis, fuse multiple signals (e.g. radar presence plus sound level) with explicit confidence, attach freshness timestamps, run health/self-tests, emit an explicit "unknown" state when data is stale or missing, and document units and ranges in the contract. Use when adding or changing a sensor, defining derived states such as occupied/free/quiet/noisy, designing sensor fusion, or debugging flapping, stale or implausible sensor values.
argument-hint: <sensor or derived signal> [contract id]
---

# Sensor Integration

## Purpose

A sensor reading is only useful when consumers know its unit, range, age and confidence, and when missing data is visible instead of silently looking like "nothing detected". This skill takes a sensor from verified capability to a documented, fused, confidence-tagged telemetry signal.

## When to use

- Bringing up a sensor or derived signal on a device (primary agents: `embedded-engineer`, `edge-ai-engineer`; `iot-engineer` for the contract).
- Defining derived states (occupancy, noise level, motion) consumed by backend logic (`architect`, `dotnet-developer` consume the contract).
- Debugging flapping, stuck or implausible values.
- Do not use for: kit/toolchain verification (use `infineon-psoc-development`), ML model training (use `embedded-ai`), MQTT topics/QoS (use `mqtt-integration`), simulator implementation (use `device-simulation`).

## Prerequisites

- Capability row for the sensor in `docs/hardware/capabilities.md` with status `VERIFIED`. If not, stop and verify first.
- Feature spec / AC describing the decision the signal drives.
- Telemetry contract draft in `docs/architecture/contracts/` (e.g. `mqtt:telemetry@v1`); the architect owns it, `iot-engineer` owns MQTT detail.
- If the datasheet/driver docs do not state a parameter (range, accuracy), measure it and record as measured, or record it as an assumption.

## Procedure

1. **Confirm the sensor and driver.** Identify the exact sensor part on the kit and the official driver/middleware library (via Library Manager). Record library name/version. Do not write a register-level driver if an official one exists.
2. **Choose sampling parameters.** Derive rate from the phenomenon (e.g. presence changes in seconds; audio level needs short windows but only aggregates are published). Record sample rate, resolution, window length and publish interval, and their CPU/power cost.
3. **Calibrate.** Define the calibration procedure (offset/baseline in an empty room, background noise floor, IMU bias), where calibration values are stored, and when it reruns. Record per-device calibration results with date.
4. **Filter and debounce.** Apply the minimum processing that meets the requirement: moving average/median for noise, debounce for binary signals, hysteresis with separate enter/exit thresholds and minimum dwell time for state changes. Document parameters as named constants.
5. **Define derived states explicitly.** Every derived state enum includes `unknown`. Example: occupancy `occupied | vacant | unknown`; noise `quiet | moderate | loud | unknown`.
6. **Fuse with explicit confidence.** When combining signals (e.g. radar presence + sound level + desk motion), write the fusion rule as a table: input combination → output state → confidence (0..1). Disagreement lowers confidence; never let one missing input default to "vacant".
7. **Timestamp and sequence.** Each reading carries device timestamp (UTC, source of time sync stated), monotonic sequence number, and for windows `windowStart`/`windowEnd`. State the sync method (e.g. SNTP) and behavior before time is synced.
8. **Freshness and staleness.** Define max age per signal (e.g. 3× publish interval). Device: if a sensor stops delivering, publish `unknown` with a reason. Consumer: if no data within max age, treat as `unknown` — never as false/free.
9. **Health and self-test.** At boot and periodically: driver init result, plausibility (value in physical range, not stuck for N windows), error counters. Publish health in the status message (`ok | degraded | failed` + reason code).
10. **Document the contract.** For each field: name, type, unit (SI or dB(A) etc.), range, resolution, accuracy (measured or datasheet, labelled), null/unknown semantics, update interval, max age. Request contract changes through the `architect`; breaking changes need a new major version.
11. **Test.** Host tests for filters, hysteresis and fusion tables (boundary and flapping sequences, stale inputs); on-target checks per `hardware-verification`.

## Engineering checklist

- [ ] Sensor capability `VERIFIED`; official driver and version recorded.
- [ ] Sample rate, resolution, window and publish interval documented with rationale.
- [ ] Calibration procedure and stored values documented.
- [ ] Hysteresis/debounce parameters are named constants with documented values.
- [ ] Every derived state includes `unknown`; missing/stale input never maps to false/free.
- [ ] Fusion rule table with confidence values exists and is unit-tested.
- [ ] Readings carry UTC timestamp, sequence number and (if windowed) window bounds.
- [ ] Max age defined per signal; consumers implement staleness → `unknown`.
- [ ] Health status and reason codes published.
- [ ] Units, ranges, accuracy (measured vs datasheet) documented in the contract.

## Common mistakes

- `occupied = false` when the radar task crashed → publish `unknown` and a health reason.
- Single threshold causing flapping at the boundary → separate enter/exit thresholds + dwell time.
- Unit-less fields (`level: 63`) → name the unit (`soundLevelDbA`) and range in the contract.
- Fusion by "OR everything" → occupancy then never clears; use a rule table with confidence.
- Device time used before SNTP sync → flag `timeSynced: false` or use sequence numbers until synced.
- Copying datasheet accuracy as measured accuracy → label the source.
- Publishing raw microphone samples to compute dB on the backend → compute aggregates on device.

## Output contract

- Signal section in the contract file `docs/architecture/contracts/<kind>-<name>-v<major>.md` (proposed via `architect`/`iot-engineer`): fields, units, ranges, unknown semantics, max age.
- Firmware code and host tests within the allow-list; calibration procedure in `docs/hardware/sensors/<sensor>.md`.
- Updated capability row (`docs/hardware/capabilities.md`) if new behavior was verified.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with test commands and evidence class.

## Verification

- Host tests cover: boundary values, flapping sequence, stale input → `unknown`, conflicting inputs → reduced confidence.
- On target: unplug/disable the sensor (or stop its task) and observe `unknown` + degraded health within max age.
- Contract review by `architect` confirms every field has unit, range and unknown semantics.

## References

- https://documentation.infineon.com/psocedge/
- https://www.infineon.com/modustoolbox
- https://github.com/Infineon (sensor driver libraries and `mtb-example-*`)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — contract IDs, evidence classes
- [engineering-standards.md](../../../docs/engineering/engineering-standards.md)
