# Hardware Capability Verification Log — PSoC Edge E84 (SpacePulse)

| Field | Value |
|---|---|
| Owner | embedded-engineer (INIT-T04, attempt 3, offline) |
| Date | 2026-11-27 |
| Evidence class available | **None.** No `HW-PHYSICAL` or `HW-REMOTE` evidence exists. Every row below is `UNVERIFIED`. |
| Method | Offline desk review of repo docs + local tooling probe. **No web lookups were made**; kit contents come from an earlier web observation recorded in [technology-baseline.md](../engineering/technology-baseline.md) (line 24). |

## Target

| Field | Value |
|---|---|
| Kit name / ordering code | PSoC Edge E84 Evaluation Kit — ordering code **UNVERIFIED** (confirm on box/label; check https://www.infineon.com/) |
| Board revision / MCU part number | UNKNOWN — read from silkscreen at the hardware spike |
| Cores (per vendor documentation, to be confirmed) | Arm Cortex-M55 + Ethos-U55 NPU, Arm Cortex-M33 — which core runs Wi-Fi/MQTT vs. sensing is TBD from the chosen code example |
| ModusToolbox version | **Not installed** on this machine (see local probe) |
| BSP / middleware versions | UNKNOWN — record from `make get_libs` output at the spike |
| Kit components (per earlier web observation, to be confirmed) | microphone, IMU, XENSIV 60 GHz radar, 4.3" touch display, USB camera module, AIROC Wi-Fi/BT |

## Local tooling probe (2026-11-27, actual output)

| Command | Output | Meaning |
|---|---|---|
| `Test-Path C:\Infineon` | `False` | no Infineon install at default root |
| `Test-Path "$env:USERPROFILE\ModusToolbox"` | `False` | ModusToolbox not installed |
| `Get-Command make -ErrorAction SilentlyContinue` | *(no output)* | no `make` on PATH |
| `Get-PnpDevice -PresentOnly \| Where FriendlyName -match 'KitProg\|Infineon\|Cypress'` | *(no output)* | no kit / KitProg probe connected |

## Access path (DEC-013, 2026-11-27)

The team has **no E84 kit**. The only access path for **every row C1–C9** is the **Infineon Live Lab** ("PSOC™ Edge E84 Evaluation", TenXer Labs; best achievable class **`HW-REMOTE`**). `HW-PHYSICAL` is not achievable this release. Statuses stay `UNVERIFIED` until observed in a Live Lab session. Per-row feasibility over Live Lab:

| Row | Live Lab feasibility (UNKNOWN until session, see [hardware-strategy §2](hardware-strategy.md)) |
|---|---|
| C1 radar presence | Level A: vendor example via video/log (L3/L4); Level B: our firmware (L6) |
| C5/C6/C7 Wi-Fi, MQTT, SNTP, heartbeat | requires custom firmware upload (L6) + network egress to an internet-reachable broker (L7) + security-engineer approval |
| C2 mic, C4 LED/display | no controllable sound source / only via video; not planned |
| C3, C8, C9 | out of scope (unchanged) |

## Capabilities per SpacePulse use case

Status vocabulary: `VERIFIED` (ran on this kit, evidence linked) · `UNVERIFIED` (per vendor documentation, to be confirmed at the hardware spike) · `NOT_SUPPORTED` (evidence only). Code-example names are **candidates from memory, not confirmed** — search the official list before use: https://github.com/Infineon?q=mtb-example-psoc-edge and ModusToolbox Project Creator.

| # | Use case (story) | Kit component | Candidate starting code example (confirm) | Official source to check | Status | Dev-h | Risk | SIMULATED fallback |
|---|---|---|---|---|---|---|---|---|
| C1 | Presence → `occupancy` Occupied/Vacant (US-015, BR-017 v2: no people count) | XENSIV 60 GHz radar | PSoC Edge radar presence detection example (e.g. `mtb-example-psoc-edge-*radar*presence*`) | https://github.com/Infineon , https://documentation.infineon.com/psocedge/ | `UNVERIFIED` | 4 (on top of C5) | **High** — radar lib/licence, presence vs. static-person sensitivity, vacancy timeout unknown | `sim-` device, `source: simulated` (US-007) |
| C2 | Noise level → `sound.levelDbA`, relative, per ≥ 10 s, no audio off-device (US-026, BR-028/030) | PDM microphone | PSoC Edge PDM/PCM microphone example (e.g. `mtb-example-psoc-edge-pdm-*`) | https://github.com/Infineon | `UNVERIFIED` | 4 | Medium — uncalibrated ⇒ "relative level"; RMS→dB on device | simulator `quiet-zone` scenario (US-025) |
| C3 | Potential forgotten item (US-027 sim / US-029 WONT) | USB camera + Ethos-U55 | DEEPCRAFT / ML examples (not started) | https://developer.imagimob.com/ | `UNVERIFIED` — **out of scope** (WONT, BR-030 no cameras) | 0 | High (privacy, model) | simulator `forgotten-item` scenario only |
| C4 | Eco/Comfort indicator + `ack` (US-022, BR-025) | on-board user LED; 4.3" display (optional) | PSoC Edge GPIO/LED blink (LED); graphics/LVGL display example (display) | https://github.com/Infineon | `UNVERIFIED` | 2 (LED) / +4 (display) | Low (LED) / Medium (display stack, memory) | simulated indicator (US-020) |
| C5 | Wi-Fi join + MQTT client: QoS 1, LWT, retained `status`, clean session, keep-alive 15 s, user/pass auth, plain 1883 on demo LAN | AIROC Wi-Fi + MQTT middleware | PSoC Edge Wi-Fi MQTT client example (e.g. `mtb-example-psoc-edge-wifi-mqtt-client`) | https://github.com/Infineon (search `mqtt`), https://github.com/Infineon/mqtt | `UNVERIFIED` — LWT/retain/QoS1 support per vendor docs, to be confirmed at spike | 4 | **High** — unblocks C1/C2/C4; Wi-Fi network access in venue; client API for LWT/retain | simulator is the producer (DEC-002) |
| C6 | SNTP time → `timeSynced` | lwIP SNTP (via Wi-Fi stack) | SNTP usage inside Wi-Fi examples or lwIP `sntp` app | https://github.com/Infineon (search `sntp`) | `UNVERIFIED` | 1 | Low–Medium — if absent, send `timeSynced:false` (backend uses receive time, ADR-0006) | `timeSynced:false` is contract-valid |
| C7 | Heartbeat / `status` every 10 s, `bootId` UUID, shared `seq`, reconnect w/ backoff, drop telemetry > 30 s | firmware logic + RTOS timer, RNG for UUID | built on C5 example (FreeRTOS per vendor examples, to be confirmed) | https://github.com/Infineon | `UNVERIFIED` | 2 | Medium — RNG/TRNG source for UUID; watchdog | simulator heartbeat (US-001) |
| C8 | IMU | IMU | — | — | `UNVERIFIED` — **not needed** | 0 | — | — |
| C9 | ML runtime / Ethos-U55 | NPU | — | https://developer.imagimob.com/ | `UNVERIFIED` — **not needed** for MVP (radar presence is assumed algorithmic; confirm) | 0 | — | — |

**Dev-hour totals (estimates, firmware only, excl. toolchain install ~1–2 h):** MVP C5+C6+C7+C1 = **11 h** (aligns with US-015 = 10 h + spike buffer); +C4 LED 2 h (US-022); +C2 4–6 h (US-026).

## Contract parity gaps (vs. [device-communication §10](device-communication-and-simulation.md))

| Contract field | Gap until verified |
|---|---|
| `occupancy` | vacancy timeout (≤ 60 s) unknown — measure at spike |
| `sound.levelDbA` | always `calibrated:false` unless a calibration source is found |
| `item` | omitted (US-029 WONT) |
| `indicator` | LED only in MVP; display optional |
| `deviceId` / `source` | `pse84-<n>` / `physical` (credentials provisioned at build, never committed) |

## Change log

| Date | Change |
|---|---|
| 2026-11-27 | Initial log (INIT-T04, offline). All rows `UNVERIFIED`; no hardware, no toolchain on this machine. |
| 2026-11-27 | DEC-013: no kits; access path = Infineon Live Lab (`HW-REMOTE`) for all rows. Statuses unchanged (`UNVERIFIED`). "Hardware spike" in table text now means a Live Lab session. |
