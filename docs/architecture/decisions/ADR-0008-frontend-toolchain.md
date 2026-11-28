# ADR-0008: Frontend toolchain — Angular + Tailwind, pinned Node LTS

| Field | Value |
|---|---|
| Status | Accepted (2026-11-27, human, DEC-010) |
| Date | 2026-11-27 |
| Deciders | architect, angular-developer |
| Related | RISK-002, [technology-baseline.md](../../engineering/technology-baseline.md), ADR-0005 |

## Context
Stakeholder proposes Angular + TypeScript + Tailwind. Local Node is 23.6.0 (odd, non-LTS) with npm 8.12.1; Angular CLI warns. Latest Angular observed 22.2.x (baseline, 2026-11-06).

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Angular (current stable major) + Tailwind, Node **LTS** pinned (chosen) | Team skill; signals/httpResource; supported toolchain | Must install a second Node version |
| B. Keep Node 23 | No install | Unsupported by Angular; non-reproducible CI |
| C. React/Vite | Lighter | Stakeholder chose Angular |

## Decision
- Angular current stable major at Iteration 0 (22.x expected — UNVERIFIED until `ng new`), standalone components, signals, `HttpClient`, `@microsoft/signalr` client.
- Tailwind CSS via the Angular-documented integration (major version UNVERIFIED; pin in `package.json`).
- **Node:** pin the newest Node **LTS** listed as supported in Angular's version-compatibility table (angular.dev/reference/versions) for the chosen Angular major — expected Node 24 LTS or 22 LTS (UNVERIFIED). Pin via `src/frontend/.nvmrc`, `package.json` `engines` + `packageManager` (npm matching that Node), CI `actions/setup-node` reading `.nvmrc`, and the frontend Containerfile build stage image tag.
- Local: install the LTS via a version manager or official installer (winget is blocked); keep Node 23 out of the build path.
- Generated TypeScript types for REST DTOs from the OpenAPI document are optional; contract types are hand-written in `src/frontend/src/app/contracts/` mirroring the contract docs.

## Consequences
- Positive: reproducible builds; RISK-002 closed once pinned.
- Negative: developers must switch Node versions.

## Verification
CI fails if `node --version` ≠ `.nvmrc`; `ng version` output recorded in technology-baseline at Iteration 0.
