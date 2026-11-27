---
name: 'Embedded C/C++'
description: 'Conventions for firmware on Infineon PSoC Edge and other microcontrollers.'
applyTo: '**/*.c, **/*.h, **/*.cpp, **/*.hpp, **/*.cc, **/Makefile, **/*.mk, **/*.mtb, **/design.modus'
---
# Embedded C/C++ conventions

Procedures: `infineon-psoc-development`, `embedded-cpp`, `sensor-integration`, `embedded-ai`, `hardware-verification` skills.

**Source of truth**
- Use only APIs present in the installed BSP/HAL/PDL/middleware (check generated API docs and headers). Never invent functions, registers, pins or peripherals.
- Start from official ModusToolbox code examples; keep their license headers; record the example name and version.
- Every hardware capability used is listed in `docs/hardware/capabilities.md` with source link and evidence class.

**Naming and organization**
- C: `snake_case` functions/variables, `UPPER_CASE` macros/constants, module prefix on public symbols (`occupancy_init`). C++: follow the existing project style.
- One module per responsibility (`sensors/`, `inference/`, `comms/`, `app/`); headers expose the minimal API; `static` for file-local symbols.

**Memory and timing**
- No dynamic allocation after initialization in production paths; fixed-size buffers with explicit bounds checks.
- ISRs are short: capture data, signal a task, return. Shared data is `volatile`/atomic or protected.
- Every blocking I/O has a timeout; long operations run in RTOS tasks with sized stacks; enable the watchdog.

**Errors and logging**
- Check every return code (`cy_rslt_t` or equivalent); propagate or handle; never ignore silently.
- Leveled logging with compile-time removal for verbose levels; no logging inside ISRs.

**Communication and privacy**
- Device payloads follow the versioned MQTT contract exactly; include device timestamp and sequence number.
- Never transmit raw audio or camera frames; transmit derived classes/values with confidence.
- No credentials in source; provision via configuration not committed to Git.

**Safety**
- No direct control of mains-powered equipment or building safety systems.

**Build and verification**
- Compiler warnings as errors (`-Wall -Wextra -Werror` or the toolchain equivalent); static analysis (cppcheck/clang-tidy) where available.
- Host-side unit tests for pure logic (filters, state machines, payload encoding).
- Record firmware version/commit with every hardware test result.
