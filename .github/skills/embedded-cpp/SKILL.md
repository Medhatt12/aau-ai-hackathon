---
name: embedded-cpp
description: Engineering rules and review procedure for production embedded C/C++ firmware - deterministic static memory, short ISRs with volatile/atomic hand-off to tasks, RTOS task priorities and stack sizing, watchdog, fault handling and logging, fixed-size bounded buffers, explicit endianness, timeouts on every I/O, power management, host-side unit tests, static analysis and warnings-as-errors. Use when writing, refactoring or reviewing microcontroller C/C++ code, designing RTOS tasks or interrupt handlers, adding a driver or protocol parser, chasing hangs/resets/memory corruption, or setting up firmware unit tests and static analysis.
argument-hint: <module or file> [concern e.g. isr|rtos|memory|tests]
---

# Embedded C/C++

## Purpose

Firmware fails differently from server code: a heap fragment, a blocking call in an ISR or an unchecked length field turns into a field reset that nobody can debug. This skill defines the concrete coding, structure and verification rules that keep microcontroller code deterministic, bounded and testable off-target.

## When to use

- Writing or changing firmware modules, drivers, parsers or RTOS tasks (primary agent: `embedded-engineer`; also `edge-ai-engineer`, `iot-engineer` for on-device code).
- Reviewing firmware diffs (`code-reviewer`).
- Diagnosing hard faults, watchdog resets, stack overflows, hangs or data corruption.
- Do not use for: vendor tool flow, BSP and capability verification (use `infineon-psoc-development`), sensor semantics (use `sensor-integration`), ML pipeline (use `embedded-ai`).

## Prerequisites

- Target MCU, RTOS (if any) and toolchain versions from the project files; coding rules from [engineering-standards.md](../../../docs/engineering/engineering-standards.md).
- Memory budget (flash/RAM per core) from the map file or linker script.
- A host build of the portable logic (CMake or Makefile) or a task to create one. If none exists, record it as a gap and create the minimal host test target in the same task when within the allow-list.

## Procedure

1. **Partition the code.** Separate hardware access (HAL/PDL calls, registers) from portable logic (parsers, state machines, filters, protocol encoding) behind small interfaces, so logic compiles and is tested on the host.
2. **Memory: allocate at init, never in hot paths.**
   - No `malloc`/`new`/`std::vector` growth/`std::string` concatenation in ISRs, periodic loops or after startup. Use static buffers, fixed pools, or RTOS static-creation APIs.
   - Every buffer has a compile-time size constant; every write is bounds-checked (`len <= sizeof(buf)`), every copy uses explicit lengths. No `strcpy`/`sprintf`; use `snprintf` and check the return value for truncation.
   - In C++: no exceptions/RTTI unless the project explicitly enables them; prefer `std::array`, `std::span`-like views, `constexpr`.
3. **ISRs: short and non-blocking.** Read/clear the source, copy minimal data, signal a task (queue/semaphore/task notification "FromISR" variants), return. No logging, no blocking calls, no floating point unless the port saves FPU context. Shared variables are `volatile` *and* accessed atomically (critical section or atomic types); `volatile` alone is not synchronisation.
4. **RTOS task design (FreeRTOS or the project RTOS).** One responsibility per task; document period, priority, deadline and stack size in a task table in the module README. Priorities: hard-real-time I/O highest, comms middle, logging/telemetry lowest. Size stacks from measurement (`uxTaskGetStackHighWaterMark` or equivalent) plus margin; enable stack-overflow and malloc-failed hooks in debug builds. Avoid priority inversion: use mutexes (with inheritance) not binary semaphores for shared resources; never hold a mutex across blocking I/O.
5. **Timeouts on all I/O and waits.** Every bus transaction, queue receive, network call and event wait has a finite timeout and a handled timeout path (retry with bound, degrade, report). `portMAX_DELAY`/infinite waits only for idle-loop task inboxes, documented.
6. **Watchdog.** Enable the hardware watchdog in release builds. Kick it from a supervisor that confirms all critical tasks checked in within their period, not from a timer ISR.
7. **Fault handling and logging.** Implement HardFault/assert handlers that capture PC/LR/fault status registers and reset reason into a no-init RAM region or flash log, then reset. On boot, read and report the previous reset reason. Logging is rate-limited, level-filtered, and never in ISRs.
8. **Data representation.** Serialize with explicit byte order (encode/decode helpers), fixed-width types (`uint16_t`), no struct memcpy onto wire formats, no reliance on padding. Validate every field from external input (length, range, enum) before use.
9. **Power management.** Use RTOS tickless idle/low-power modes as documented for the device; disable unused peripherals; document wake sources and their latency impact. Measure, do not estimate, current claims.
10. **Host unit tests.** Test portable logic with a host framework (Unity, CppUTest or GoogleTest — use the one the repo already has). Cover boundaries: zero length, max length, overflow by one, malformed input, timeout paths, counter wrap-around.
11. **Static analysis and warnings.** Compile with high warning levels (e.g. `-Wall -Wextra -Wshadow -Wconversion` for GCC/Clang) and warnings-as-errors for project sources (not vendor libraries). Run cppcheck and/or clang-tidy; apply a documented MISRA-inspired subset (no recursion, no dynamic allocation after init, single exit for ISRs, all `switch` with `default`). Record suppressions with justification.
12. **Report** commands and actual results (build, tests, analysis, map-file RAM/flash usage) in the completion report.

## Engineering checklist

- [ ] No dynamic allocation in ISRs, periodic loops, or after init (grep for `malloc`, `new`, `free`, `realloc`).
- [ ] Every ISR only captures data and signals a task; uses `FromISR` APIs.
- [ ] Shared ISR/task data is `volatile` and accessed atomically.
- [ ] Task table (period, priority, stack, high-water mark) exists and is current.
- [ ] Every blocking call has a finite timeout and handled error path.
- [ ] Watchdog enabled in release; fed by a task-health supervisor.
- [ ] Fault handler stores and reports reset reason.
- [ ] All external input bounds/range-checked; explicit endianness on the wire.
- [ ] Host unit tests run and pass; boundary cases present.
- [ ] Zero warnings in project sources; static analysis clean or suppressions justified.
- [ ] RAM/flash usage from map file recorded against budget.

## Common mistakes

- `volatile bool flag` used as a lock between ISR and task → use a task notification/queue or critical section.
- `printf` inside an ISR to debug → set a flag/counter, log from a task.
- Stack size copied from an example and never measured → read high-water marks under worst-case load.
- Infinite `while (!ready)` spin waiting for a peripheral → bounded wait with timeout and error code.
- Kicking the watchdog from a timer ISR → hides deadlocked tasks; use a supervisor.
- Casting a received byte buffer to a struct → decode field by field with length checks.
- Only testing on target → move logic behind interfaces and test on host.
- Turning off a warning globally to get a build → fix it or locally suppress with justification.

## Output contract

- Source changes within the assigned allow-list; host test target and tests alongside the module.
- Module README (or section in `docs/hardware/`) with task table, memory budget and wake sources.
- Static analysis configuration and suppression list committed with justifications.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with build/test/analysis commands, actual results, RAM/flash figures; unexecuted on-target checks reported as `NOT_RUN`.

## Verification

- Host test command passes on a clean checkout; tests fail when the guarded logic is broken (spot-check one).
- Static analysis command output attached; no new unsuppressed findings.
- Target build has zero warnings in project sources; map file within budget.
- On-target soak (see `hardware-verification`) shows no watchdog/fault resets and stable stack high-water marks.

## References

- https://www.freertos.org/Documentation/
- https://cppcheck.sourceforge.io/
- https://clang.llvm.org/extra/clang-tidy/
- https://github.com/ThrowTheSwitch/Unity
- https://github.com/google/googletest
- [engineering-standards.md](../../../docs/engineering/engineering-standards.md)
- [definition-of-done.md](../../../docs/engineering/definition-of-done.md)
