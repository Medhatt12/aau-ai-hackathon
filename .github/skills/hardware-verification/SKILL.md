---
name: hardware-verification
description: Plan, execute and honestly report verification of embedded/IoT features on real hardware - bench setup record, firmware version and hash, evidence class labelling (HW-PHYSICAL, HW-REMOTE, SIMULATED), step-by-step test cases with expected results, end-to-end latency measurement (sensor to MQTT to backend to UI), soak tests, power-cycle and reconnect tests, safety checks (no mains switching), photo/log evidence, NOT_RUN reporting and comparison with simulator behavior. Use when a feature touching firmware, sensors, edge AI or device connectivity needs QA or integration evidence, before a hardware demo, after a firmware/model/BSP change, or when simulated and physical behavior must be compared.
argument-hint: <FEAT-### or firmware version> [HW-PHYSICAL|HW-REMOTE]
---

# Hardware Verification

## Purpose

Hardware results are expensive to reproduce and easy to overstate. This skill makes hardware tests repeatable (recorded setup, firmware hash, scripted steps), measurable (timestamps, latency, soak duration) and honest (evidence class, `NOT_RUN`, failures recorded as found), so gates can rely on them.

## When to use

- QA or integration evidence for features involving devices (primary agents: `qa-engineer`, `integration-engineer`; executed with `embedded-engineer`/`edge-ai-engineer`).
- Before a demo with physical hardware (`demo-preparation`).
- After changes to firmware, BSP, model or broker configuration.
- Do not use for: simulator-only testing (use `device-simulation`, evidence `SIMULATED`), capability discovery (use `infineon-psoc-development`), model metric evaluation (use `embedded-ai`).

## Prerequisites

- Feature ACs (`US-###-AC<n>`) and test plan in `docs/quality/test-plans/FEAT-###.md` ([test-plan.md](../../../docs/templates/test-plan.md)).
- Build and flash procedure (`docs/hardware/build-and-flash.md`) and capability log (`docs/hardware/capabilities.md`).
- Access to the board (local → `HW-PHYSICAL`, remote lab → `HW-REMOTE`) and to broker/backend/UI of the target environment.
- If no hardware is available: do not substitute the simulator silently; mark hardware cases `NOT_RUN` (or `BLOCKED` with owner) and optionally run the simulated variant labelled `SIMULATED`.

## Procedure

1. **Safety check first.** Confirm the setup uses only low-voltage, kit-powered components. The prototype must not switch mains-powered equipment or interact with building safety systems (fire, access control, alarms). Actuator commands drive indicators (LED, display, relay-free mock) only. Record the check; any violation stops the test (`BLOCKED`).
2. **Record the bench setup:** board name/revision/serial, attached modules, power source, USB/debug probe, host OS, tool versions, room conditions (size, distance to sensor, mounting height, background noise), network (Wi-Fi SSID name only, broker address), photo of the setup.
3. **Identify the software under test:** firmware version and SHA-256 of the flashed image, model ID/version/hash, backend/UI commit, broker config version. Capture the boot log showing the firmware version.
4. **Write test cases** (ID `<FEAT>-HW-TC##`): preconditions, numbered steps, expected result linked to an AC, measurement method, pass criteria with tolerance. Include functional, negative (sensor covered/disconnected), boundary (detection range edge) and recovery cases.
5. **Synchronize clocks.** Ensure device (SNTP), backend and measurement host share a time source; record max observed offset. Without sync, measure latency with a single observer (e.g. video of physical event + UI with a visible clock).
6. **Measure end-to-end latency.** Trigger a physical event (enter room), timestamp at: event, device publish (`deviceTime`), broker receipt (subscriber log), backend processing (log), UI update. Run ≥ 10 repetitions; report min/median/p95/max, not a single best value.
7. **Connectivity and power tests:** power-cycle board (boot to first telemetry time), Wi-Fi loss and restore, broker restart, backend restart. Expected: LWT `offline`, consumers show `unknown`, automatic reconnect, no duplicate side effects, retained status correct.
8. **Soak test.** Run for a defined duration (e.g. ≥ 2 h, longer for release) with periodic events; record resets (with reason), memory/stack high-water marks if exposed, message counts sent vs received, gaps.
9. **Execute and record honestly.** Each case result `PASSED` | `FAILED` | `NOT_RUN` | `NOT_APPLICABLE` | `BLOCKED` with evidence (log excerpt path, photo, video, broker capture). Record deviations from steps. A failure is reported as `DEF-###` candidate with reproduction steps, never retried until green without noting the attempts.
10. **Compare with simulator.** Run the equivalent simulator scenario; tabulate differences (timing, flapping, confidence ranges, reconnect behavior). Differences feed simulator updates or defects.
11. **Report** with the evidence class on every result and an overall verdict `PASS` | `FAIL` | `BLOCKED`.

## Engineering checklist

- [ ] Safety check recorded; no mains or building safety systems involved.
- [ ] Bench setup recorded with photo.
- [ ] Firmware hash, model version and backend commit recorded; boot log captured.
- [ ] Every test case maps to an AC and has expected result and pass criteria.
- [ ] Latency measured with ≥ 10 repetitions; distribution reported.
- [ ] Power-cycle, Wi-Fi loss, broker restart cases executed or `NOT_RUN` with reason.
- [ ] Soak duration and reset count recorded.
- [ ] Every result carries evidence class; no simulated result labelled HW.
- [ ] Simulator comparison table present (or `NOT_RUN` with reason).

## Common mistakes

- "Tested on hardware" without firmware hash → results cannot be tied to a build.
- Reporting the best latency run → report median and p95 over repetitions.
- Skipped case left blank or marked passed → `NOT_RUN` with reason.
- Simulator run used to close a hardware AC → only `HW-PHYSICAL`/`HW-REMOTE` closes hardware ACs.
- Retrying a flaky case until it passes → record every attempt; flakiness is a finding.
- Connecting a relay to a desk lamp for the "energy mode" demo → indicators only.
- Clocks unsynchronized → latency numbers meaningless; sync or use single-observer method.

## Output contract

- Test cases in `docs/quality/test-plans/FEAT-###.md` (owned by `qa-engineer`, [test-plan.md](../../../docs/templates/test-plan.md)).
- Run record at `docs/hardware/verification/<FEAT>-<YYYYMMDD>-<evidence-class>.md` with setup, versions/hashes, per-case results, latency table, soak summary, simulator comparison, attachments.
- QA report `QA-<FEAT>` or integration report `INT-<ITER|FEAT>` ([integration-report.md](../../../docs/templates/integration-report.md)) referencing the run record; verdict `PASS` | `FAIL` | `BLOCKED`.
- Defect candidates per [defect-report.md](../../../docs/templates/defect-report.md).

## Verification

- A second engineer can repeat one case from the run record alone and obtain a consistent result.
- Firmware hash in the report matches the boot log and the build artifact.
- Count of `PASSED` results equals the number of cases with attached evidence.

## References

- https://documentation.infineon.com/psocedge/
- https://mosquitto.org/documentation/
- [quality-gates.md](../../../docs/engineering/quality-gates.md)
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes, check results
