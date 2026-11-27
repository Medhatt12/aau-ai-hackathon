---
name: performance-review
description: Evidence-based performance review - identify performance-critical paths (telemetry ingestion, real-time fan-out, dashboard queries, device resource use, frontend bundle), define explicit budgets (p95 latency, throughput, memory, bundle size), measure before optimizing with appropriate tools, analyze query and rendering hot spots, and report findings with measurements. Use when a feature has a non-functional requirement, when a change touches a hot path, when a regression in latency/throughput/memory is suspected, or before release of real-time features.
argument-hint: <FEAT-### or component>
---

# Performance Review

## Purpose

Ensure performance-critical paths meet explicit, measured budgets without premature optimization. Every claim ("fast enough", "slow") must be backed by a reproducible measurement.

## When to use

- A story carries a latency/throughput/resource requirement (`product-owner`/`architect` NFR).
- A change touches a hot path: message ingestion, broadcast to clients, aggregate/dashboard queries, firmware sampling loop, initial page load.
- A regression is suspected or reported (`DEF-###`).
- Agents: `architect` (budgets), `dotnet-developer`, `angular-developer`, `database-engineer`, `embedded-engineer`, `iot-engineer`, `qa-engineer`; `code-reviewer` flags risks for this skill.
- Do not use for: functional correctness (`automated-testing`), capacity planning for infrastructure not yet required.

## Prerequisites

- Budgets from the feature spec, ADR or architecture overview. If absent, propose budgets to `architect` and record them as an assumption — do not invent pass/fail silently.
- A reproducible environment (compose stack, release build, seeded data volume representative of the target, simulator able to generate load).
- Tooling available in the repo or installable with approval (see `dependency-management`).

## Procedure

1. **Identify critical paths** and write each as a measurable scenario, e.g. "N simulated devices publish telemetry every T seconds; end-to-end latency from publish to dashboard update".
2. **Define budgets** per path: p95/p99 latency, sustained throughput, error rate, memory/CPU ceiling (backend), RAM/flash/duty cycle (device), initial JS bundle size and Largest Contentful Paint (frontend).
3. **Measure the baseline** before changing anything; record environment, build configuration (Release), data volume and command.
4. **Choose the right tool:**
   - Micro-level .NET code: BenchmarkDotNet (Release, no debugger).
   - Live .NET process: `dotnet-counters` (GC, thread pool, exceptions), `dotnet-trace` for hot stacks.
   - HTTP/load: k6 or a simple scripted load client; MQTT load via the simulator with configurable device count/rate.
   - Frontend: browser Performance panel, Lighthouse, production build stats (`ng build` budgets).
   - Device: toolchain map file for flash/RAM, on-target timing via timers/GPIO; evidence class `HW-PHYSICAL`/`HW-REMOTE` vs `SIMULATED`.
5. **Analyze hot spots:**
   - Data: N+1 queries (enable EF Core SQL logging), missing indexes for filter/sort columns, tracking queries used for read-only views (`AsNoTracking`), unbounded result sets (paging/projection).
   - Real-time: per-message DB writes and broadcasts; batch/coalesce updates, throttle per room/group, send to groups not all clients.
   - Frontend: excessive change detection (prefer `OnPush`/signals per repo standards), unsubscribed streams, large dependencies in the initial bundle (lazy-load routes).
   - Backend: sync-over-async, thread-pool starvation, large allocations per message.
6. **Change one thing at a time**, re-measure with the same scenario, and keep only changes with measured benefit that do not compromise correctness or readability.
7. **Add guards:** build budgets (Angular `budgets`), benchmark or load script committed with instructions, optional CI smoke check with generous thresholds.
8. **Report** findings with before/after numbers and residual risk.

## Engineering checklist

- [ ] Every critical path has a written scenario and budget.
- [ ] Baseline measured in Release/production build with recorded command and environment.
- [ ] Each optimization has before/after measurement from the same scenario.
- [ ] Query hot spots checked for N+1, missing indexes, unbounded results.
- [ ] Real-time fan-out bounded (grouping, throttling or batching) when message rate > UI need.
- [ ] Evidence class stated for device measurements.
- [ ] Load scripts/benchmarks committed and reproducible.

## Common mistakes

- Optimizing by intuition before measuring → baseline first.
- Benchmarking Debug builds or with the debugger attached → Release, no debugger.
- Reporting averages only → report p95/p99 and error rate.
- Measuring with an empty database → seed representative volumes.
- Caching everything to fix a slow query → fix the query/index; cache only with explicit invalidation design.
- Broadcasting every telemetry message to every client → coalesce and send to groups.
- Calling simulator throughput "device performance" → state `SIMULATED`.

## Output contract

- Findings section in the review or completion report: path, budget, measured value (p95, throughput, memory), tool and command, environment, verdict per budget `PASSED` | `FAILED` | `NOT_RUN`.
- Performance findings in reviews follow severity `BLOCKER`…`SUGGESTION` and the report's finding ID scheme.
- Budgets that change are proposed to `architect` (ADR via [adr.md](../../../docs/templates/adr.md)); risks recorded via orchestrator in [risk-register.md](../../../docs/templates/risk-register.md) format.
- Scripts in the repo (e.g. `tests/performance/`), never only in chat.

## Verification

- Re-running the committed script/benchmark reproduces the reported numbers within reasonable variance.
- Angular build fails when bundle budgets are exceeded.
- Reviewer checks that before/after numbers come from identical scenarios.

## References

- https://benchmarkdotnet.org/
- https://learn.microsoft.com/dotnet/core/diagnostics/dotnet-counters
- https://learn.microsoft.com/ef/core/performance/
- https://learn.microsoft.com/aspnet/core/signalr/scale
- https://k6.io/docs/
- https://developer.chrome.com/docs/lighthouse/overview
- https://angular.dev/tools/cli/build
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
