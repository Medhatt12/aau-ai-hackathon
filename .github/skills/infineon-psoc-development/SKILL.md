---
name: infineon-psoc-development
description: Evidence-first procedure for building firmware on Infineon PSOC (e.g. PSOC Edge E84 evaluation kit) with ModusToolbox - identify the exact kit/BSP revision, start from an official code example, manage BSP and middleware with Library Manager, respect the multi-core layout, build/program/debug with the documented make targets, and keep a capability verification log in docs/hardware/capabilities.md. Use when creating or changing PSOC firmware projects, adding a peripheral, sensor, display or connectivity (Wi-Fi/MQTT) feature on an Infineon kit, onboarding a new board or BSP version, or when a claim about what the kit can do needs to be verified.
argument-hint: <kit name or part number> [feature/peripheral]
---

# Infineon PSOC Development

## Purpose

Prevent the most expensive embedded failure mode: building on hardware capabilities, APIs or tool flows that do not exist for the exact kit and tool version in use. This skill makes every hardware claim traceable to official Infineon documentation or code, and makes build and flash steps reproducible by any engineer.

## When to use

- Creating a new ModusToolbox application or importing one (primary agent: `embedded-engineer`; also `edge-ai-engineer`, `iot-engineer`).
- Adding a peripheral, sensor, display, camera or connectivity feature to PSOC firmware.
- Upgrading ModusToolbox, BSP or middleware versions.
- Any planning statement of the form "the kit supports X" (`architect` and `product-owner` consult the log).
- Do not use for: general C/C++ coding rules (use `embedded-cpp`), sensor signal semantics (use `sensor-integration`), ML model work (use `embedded-ai`), MQTT topic/payload design (use `mqtt-integration`), bench test execution (use `hardware-verification`).

## Prerequisites

- Kit identity: exact product name and ordering code from the box label or board silkscreen (e.g. `KIT_PSE84_EVAL`) and board revision.
- ModusToolbox installed; version recorded. Target versions live in [technology-baseline.md](../../../docs/engineering/technology-baseline.md); do not pin versions in code comments or here.
- Access to official sources: PSOC Edge documentation hub, ModusToolbox pages, Infineon GitHub code examples (`mtb-example-*`), kit user guide.
- If the kit or revision is unknown: inspect the physical board and the existing project (`Makefile` `TARGET=`, `deps/*.mtb`, `bsps/`), record the assumption, and escalate to the `orchestrator` before writing code that depends on it.

## Procedure

1. **Identify the target.** Record kit name, board revision, MCU part number, ModusToolbox version, BSP name and version (from Library Manager or `deps/`). Write them to the header of `docs/hardware/capabilities.md`.
2. **Verify the toolchain.** Use the version check documented for your installed release (Dashboard "about", or `make get_app_info` inside an application if your version documents it). Record the actual output. If a make target is not in the user guide for your version, do not use it.
3. **Start from an official code example.** Use Project Creator (GUI or CLI as documented for your version) or clone a matching `mtb-example-*` repository from https://github.com/Infineon. Prefer the example that already exercises the peripheral you need. Record example name and tag/commit in the build doc.
4. **Manage libraries with Library Manager.** Add/update BSP and middleware only through Library Manager (or the `.mtb` files it generates), then run `make getlibs`. Never copy library sources into the application tree.
5. **Understand the multi-core layout.** Read the kit/device documentation and the code example README to determine which cores exist, which core runs which project (e.g. separate per-core project folders), how they boot, and how they share memory/IPC. Record this with source links. Never assume a core assignment from another device family.
6. **Verify every capability before use.** For each peripheral/feature (radar, microphone, IMU, camera, display/graphics library, Wi-Fi, Bluetooth, ML runtime/accelerator, secure storage) add a row using [templates/capabilities-table.md](templates/capabilities-table.md): source link, proving code example, status and evidence class. Status `UNVERIFIED` blocks implementation that depends on it.
7. **Look up APIs; never invent them.** Use the API reference shipped with the pulled HAL/PDL/middleware version (library `docs` folders in the shared/libs directory) or the online reference for that exact version. Search the headers for every function name before using it.
8. **Configure with the official configurators.** Change pins, clocks and peripherals in Device Configurator (or the relevant configurator); commit the design files, never hand-edit generated code.
9. **Connectivity.** If Wi-Fi/MQTT is required, start from the official Wi-Fi/MQTT client code example for the kit and confirm in the middleware release notes that the kit is supported. Credentials and broker addresses come from a git-ignored config header or a provisioning step.
10. **Build, program, debug.** Use the make targets documented for your ModusToolbox version (typically `make build`, `make program`, plus IDE debug launch configs; verify in the user guide). Record exact commands, `TARGET`, `TOOLCHAIN`, `CONFIG`, and the firmware hash (`Get-FileHash` / `sha256sum` of the `.hex`/`.elf`).
11. **Document build and flash** in `docs/hardware/build-and-flash.md` so a fresh machine can reproduce it: driver/probe setup, commands, expected output, known errors.
12. **Report** via the completion report with commands, actual outputs and capability rows touched.

## Engineering checklist

- [ ] Kit, board revision, MCU, ModusToolbox, BSP and middleware versions recorded.
- [ ] Project derived from a named official code example (name + tag/commit recorded).
- [ ] Libraries managed by Library Manager / `.mtb` files; `make getlibs` succeeds on a clean clone.
- [ ] Core layout documented with source links.
- [ ] Every used capability has a `VERIFIED` row with source link and evidence class.
- [ ] Every HAL/PDL/middleware function used was found in the pulled library headers.
- [ ] No secrets or Wi-Fi credentials committed.
- [ ] Build passes with zero new warnings; firmware hash recorded.
- [ ] `docs/hardware/build-and-flash.md` updated and followed once end-to-end.

## Common mistakes

- Writing code from memory of another PSoC family → APIs and core layouts differ; look up the headers for this BSP.
- "The kit has a camera, so on-device vision works" → verify a code example runs it on this kit and record it; otherwise `UNVERIFIED`.
- Editing generated configurator output by hand → change the design file in the configurator and regenerate.
- Copying middleware into `source/` to "fix" a build → use Library Manager versions; record the issue as `RISK-###` candidate.
- Using a make target found in a forum post → confirm it in the ModusToolbox user guide for the installed version.
- Marking a capability `VERIFIED` because a datasheet or marketing page mentions it → requires a running example or test on the kit (`HW-PHYSICAL`/`HW-REMOTE`).
- Hard-coding SSID/password in `main.c` → use an ignored config file or provisioning.

## Output contract

- `docs/hardware/capabilities.md` — header (kit, revision, tool and BSP versions, core layout) and capability table per [templates/capabilities-table.md](templates/capabilities-table.md); status `VERIFIED` | `UNVERIFIED` | `NOT_SUPPORTED`; evidence class `HW-PHYSICAL` | `HW-REMOTE` (`SIMULATED` never verifies a hardware capability).
- `docs/hardware/build-and-flash.md` — prerequisites, exact commands, expected output, firmware hash procedure, troubleshooting.
- Firmware project changes inside the assigned allow-list.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md); unverifiable capabilities listed as risk candidates for [risk-register.md](../../../docs/templates/risk-register.md).

## Verification

- Clean clone → `make getlibs` → `make build` succeeds using only the documented commands.
- Programming the board with the documented command succeeds; boot log captured showing firmware version/hash.
- Reviewer spot-checks three API calls against the library headers and three capability rows against their source links.

## References

- https://documentation.infineon.com/psocedge/
- https://www.infineon.com/modustoolbox
- https://github.com/Infineon (official `mtb-example-*` code examples)
- https://developer.imagimob.com/ (DEEPCRAFT Studio, for ML-related capabilities)
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes
- [templates/capabilities-table.md](templates/capabilities-table.md)
