# Hardware Strategy — PSoC Edge E84 in SpacePulse

| Field | Value |
|---|---|
| Owner | embedded-engineer (INIT-T04) |
| Date | 2026-11-27 |
| Status | Proposed — all capabilities `UNVERIFIED` ([capabilities.md](capabilities.md)) |
| Principle | The simulator is the primary producer (DEC-002). Hardware is an **add-on** that replaces one room's simulator via registry assignment; no backend change. |

## 1. MVP hardware path (one board, one room)

```
XENSIV radar → on-device presence + vacancy timeout → occupancy Occupied/Vacant
   → MQTT 3.1.1 QoS1 telemetry every 10 s ─┐
status (retained, LWT, heartbeat 10 s) ────┼─► Mosquitto (demo LAN) ─► backend → room "Orion" badge HW-PHYSICAL
cmd (Eco/Comfort) → on-board LED → ack ◄───┘   (LED only if time permits, US-022)
```

| Item | MVP scope | Not in MVP |
|---|---|---|
| Boards | **1** kit, `deviceId pse84-01`, room Orion | multi-board fleet |
| Sensing | radar presence → binary occupancy (US-015) | people count (BR-017 v2), IMU, camera |
| Messaging | `mqtt:telemetry@v1`, `mqtt:status@v1` (LWT, retained, heartbeat), SNTP | TLS (production only) |
| Actuator | on-board LED (US-022, COULD) | display (optional stretch), anything mains-powered |
| Hours (est.) | spike 6 h + US-015 firmware ≈ 10 h; LED +2 h | mic +4–6 h (US-026, COULD) |

## 2. Staged plan

| Stage | When | Work | Exit evidence |
|---|---|---|---|
| S0 Prereqs | before ITER-01 | human confirms board in hand, installs ModusToolbox, provides demo Wi-Fi | photo of board label, `make --version` / MTB version output |
| S1 Toolchain spike | ITER-01 | build + flash unmodified LED/blinky example | serial log + LED photo (`HW-PHYSICAL`) |
| S2 Wi-Fi + MQTT spike | ITER-01 | unmodified Wi-Fi MQTT example → local Mosquitto; then test LWT, retained, QoS 1 | broker log / `mosquitto_sub -v` capture |
| S3 Radar spike | ITER-01 | unmodified radar presence example; measure detect latency + vacancy timeout | serial log, ≥ 10 enter/leave trials |
| **Go/no-go** | **end of ITER-01** | see §3 | decision recorded in backlog / mvp-scope |
| S4 Integration | ITER-02 | merge radar output into MQTT client; contract payloads, `bootId`/`seq`, heartbeat, reconnect, watchdog | captured messages validate against contract schemas/fixtures |
| S5 Acceptance | ITER-02/03 | US-015 AC1–AC4 (≥ 20 trials, 5-min broker capture) | QA evidence, `HW-PHYSICAL` |
| S6 Stretch | ITER-03 | LED Eco/Comfort + ack (US-022); mic level (US-026) | per AC |

## 3. Go/no-go criteria (end of ITER-01)

All four must be **GO**; any NO-GO ⇒ fallback per backlog §"Hardware unavailable" (US-015 replaced by US-023+US-010+US-014+US-018; demo fully `SIMULATED`, labelled).

| # | Criterion | GO evidence |
|---|---|---|
| G1 | Board physically in hand and enumerates (KitProg/debug probe visible) | `Get-PnpDevice` output + label photo |
| G2 | Toolchain installed; an example builds and flashes | build log + flash log |
| G3 | Wi-Fi MQTT example connects to the SpacePulse broker on the demo network; QoS 1 + LWT + retained confirmed (or documented workaround) | broker subscription capture |
| G4 | Radar presence example detects a person entering/leaving reliably | serial log, ≥ 8/10 trials correct, vacancy timeout ≤ 60 s measured |

## 4. Simulation-only (this release)

| Feature | Reason |
|---|---|
| Forgotten-item detection (US-027; US-029 WONT) | BR-030 no cameras; model feasibility unknown (INIT-T05) |
| All other rooms | one board only |
| Fault injection (duplicates, skew, malformed…) | simulator owns it; firmware only does reboot/disconnect naturally |
| Noise level unless US-026 is pulled in | COULD |

## 5. Evidence labelling (BR-018)

| Situation | Label |
|---|---|
| Board in the room, our firmware, our broker | `HW-PHYSICAL` |
| Infineon/remote lab hardware, not on our desk | `HW-REMOTE` |
| Simulator, replay of captured hardware logs, desk analysis | `SIMULATED` / not evidence |
| Vendor documentation only | `UNVERIFIED` — never shown as a capability |

Firmware sets `source: physical`; backend derives the badge from `source` + registry. Current state: **no HW evidence of any class**.

## 6. Safety and privacy

- Actuation only on the kit's low-voltage LED (and optionally its display). No relays, no mains, no HVAC/lighting/building or safety systems (BR-025); demo checklist includes visual inspection.
- Only derived values leave the device: occupancy state, relative noise level. No radar frames, audio samples or images are transmitted or stored (BR-030, US-015-AC4).
- Wi-Fi/MQTT credentials provisioned locally at build time, never committed; plain 1883 only on an isolated demo LAN with throw-away credentials.

## 7. Prerequisites and open questions for the human

| # | Question / prerequisite | Blocks |
|---|---|---|
| Q1 | How many E84 kits are available, and exact ordering code/revision? | G1 |
| Q2 | Who installs ModusToolbox (not present on this machine) and on which PC? Admin rights available? | G2 |
| Q3 | Demo Wi-Fi: SSID type (WPA2-Personal needed; enterprise/captive portal likely unsupported — to confirm), can the broker host and kit share an isolated network/hotspot? | G3 |
| Q4 | Is a USB cable / power for the kit and the radar/display add-ons included and connected? | G1 |
| Q5 | Accept LED-only indicator for US-022 (display as stretch)? | S6 |
