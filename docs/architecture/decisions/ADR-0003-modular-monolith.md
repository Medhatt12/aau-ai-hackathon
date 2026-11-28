# ADR-0003: Modular monolith with capability modules

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect (human confirms at Gate B) |
| Related | [overview.md](../overview.md), FEAT-001…007, modular-monolith reference |

## Context
80 h hackathon budget, 3–4 developers, one demo machine. Business rules span booking, occupancy, rewards and energy with clear ownership. No requirement for independent scaling, release cadence or technology per component. Stakeholder asks for simplicity and "modules own their data, no microservices".

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Modular monolith, one .NET project per module (`Contracts` namespace public, rest `internal`) + architecture tests (chosen) | One deployable/DB; fast build; boundaries enforced by tests; extractable later | Discipline relies on tests/review |
| B. Modular monolith, 3 projects per module (Contracts/Core/Infrastructure) | Compiler-enforced boundaries | ~25 projects; slower setup for 80 h |
| C. Microservices per capability | Independent deploy | Distributed data, ops cost, no requirement |
| D. Layered single project | Fastest start | Rules tangle; no ownership |

## Decision
Option A. Projects: `SpacePulse.Host`, `SpacePulse.BuildingBlocks`, `SpacePulse.Modules.{Identity,Rooms,Bookings,Occupancy,DeviceIntegration,Rewards,Energy}`. Each module: own `DbContext`, table prefix, migrations, endpoint-mapping extension, background jobs for its own rules. Cross-module calls only via `<Module>.Contracts` interfaces/DTOs along the arrows in overview §3; reverse direction via in-process integration events dispatched **after commit**. No outbox: pollers recompute critical decisions from state (rule D7). Notifications/Analytics are planned modules, not created until their stories are scheduled.

## Consequences
- Positive: single process meets ≤ 2 s latency trivially; one SQLite file; simple compose.
- Negative: `internal` + tests instead of compiler-enforced layers; event loss on crash accepted (mitigated by D7).
- Follow-up: dotnet-developer scaffolds projects + `Architecture.Tests` in Iteration 0.

## Verification
`tests/SpacePulse.Architecture.Tests` (NetArchTest or ArchUnitNET — version UNVERIFIED, pin when added) in CI asserting D1–D6; code-review rejects new cross-module references not in overview.md (MAJOR).
