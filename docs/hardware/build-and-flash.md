# Build and Flash Guide — PSoC Edge E84 (prerequisites only)

| Field | Value |
|---|---|
| Owner | embedded-engineer (INIT-T04) |
| Date | 2026-11-27 |
| Status | **Prerequisites only. Every item is `UNVERIFIED`** — per vendor documentation, to be confirmed at the hardware spike (S1, [hardware-strategy.md](hardware-strategy.md)). No build or flash has been run (`NOT_RUN`). |

## Local machine state (probe 2026-11-27)

| Check | Result |
|---|---|
| `C:\Infineon` | absent |
| `%USERPROFILE%\ModusToolbox` | absent |
| `make` on PATH | absent |
| KitProg/Infineon/Cypress USB device | none connected |

## Prerequisites

| # | Prerequisite | Status | Confirm at |
|---|---|---|---|
| P1 | PSoC Edge E84 Evaluation Kit + USB cable for on-board debug probe (KitProg, per vendor docs) | UNVERIFIED | kit quick-start guide, https://www.infineon.com/ |
| P2 | ModusToolbox (version supporting PSoC Edge; exact minimum version unknown) incl. its bundled `make`/GCC toolchain and programming tools | UNVERIFIED | https://www.infineon.com/ (ModusToolbox download page), https://documentation.infineon.com/psocedge/ |
| P3 | Possible additional tool packs / Arm compiler / Edge-protect security tooling required by PSoC Edge projects | UNVERIFIED | PSoC Edge getting-started docs |
| P4 | BSP for the E84 eval kit (e.g. `KIT_PSE84_EVAL`, name to confirm) pulled via Project Creator / `make getlibs` | UNVERIFIED | https://github.com/Infineon (BSP repo) |
| P5 | Starting code examples: blinky/LED, Wi-Fi MQTT client, radar presence (names to confirm) | UNVERIFIED | https://github.com/Infineon?q=mtb-example-psoc-edge |
| P6 | KitProg USB driver installed by ModusToolbox on Windows | UNVERIFIED | ModusToolbox install guide |
| P7 | Serial terminal (e.g. 115200 8N1 — to confirm per example README) | UNVERIFIED | example README |
| P8 | Local Mosquitto broker (Podman) reachable from the kit on an isolated 2.4/5 GHz WPA2 network | UNVERIFIED (Wi-Fi band/security support to confirm) | AIROC module docs |
| P9 | Credentials (Wi-Fi SSID/password, MQTT user `pse84-01`/password) supplied via a local, git-ignored config — never committed | process rule | security-engineer |
| P10 | Admin rights on the build PC for install + USB drivers | UNKNOWN | human (Q2) |

## Expected flow (to be replaced with actual commands after S1)

| Step | Intended action | Status |
|---|---|---|
| 1 | Create project from example (Project Creator GUI or CLI) | NOT_RUN |
| 2 | `make getlibs` | NOT_RUN |
| 3 | `make build` (warnings as errors) | NOT_RUN |
| 4 | `make program` to flash via KitProg | NOT_RUN |
| 5 | Observe serial log / LED; record in `docs/hardware/verification/` | NOT_RUN |

Command names above follow typical ModusToolbox make targets and **must be confirmed** against the installed version's documentation before use.
