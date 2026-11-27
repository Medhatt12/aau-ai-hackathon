# Hardware Capability Verification Log (template)

Copy into `docs/hardware/capabilities.md` and fill in. One row per capability actually used or planned.

## Target

| Field | Value |
|---|---|
| Kit name / ordering code | e.g. `KIT_PSE84_EVAL` |
| Board revision | (from silkscreen/label) |
| MCU part number | |
| ModusToolbox version | (actual tool output) |
| BSP name / version | |
| Key middleware versions | |
| Core layout | which core runs which project; source link |
| Last updated / by | YYYY-MM-DD / agent |

## Capabilities

| Capability | Kit component | Official source (URL) | Proving code example (name@tag) | Status | Evidence class | Evidence (log/photo path) | Notes / limits |
|---|---|---|---|---|---|---|---|
| Presence radar | XENSIV radar | | | `UNVERIFIED` | | | |
| PDM microphone | | | | `UNVERIFIED` | | | |
| IMU | | | | `UNVERIFIED` | | | |
| USB camera | | | | `UNVERIFIED` | | | |
| Display / graphics library | | | | `UNVERIFIED` | | | |
| Wi-Fi + MQTT client | | | | `UNVERIFIED` | | | |
| ML inference runtime / accelerator | | | | `UNVERIFIED` | | | |

- Status: `VERIFIED` (ran on this kit, evidence linked) | `UNVERIFIED` (not yet proven; blocks dependent implementation) | `NOT_SUPPORTED` (official source says no, or proven absent).
- Evidence class: `HW-PHYSICAL` | `HW-REMOTE`. `SIMULATED` cannot verify a hardware capability.
- Never delete a row; change its status and add a dated note.
