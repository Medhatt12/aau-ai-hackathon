# Technology Baseline

Verified on **2026-11-27** during ecosystem initialization. Re-verify at Iteration 0 and whenever a version-specific practice is introduced. The architect owns this file; versions are pinned in project files, not here.

## Locally observed environment (initialization machine)

| Tool | Observed | Note |
|---|---|---|
| .NET SDK | 9.0.301, **10.0.302** | .NET 10 is the current LTS line — recommended target |
| Node.js | 23.6.0 | Odd-numbered, non-LTS. Angular CLI warns. Use an Angular-supported LTS Node version (check Angular's version compatibility table) |
| npm | 8.12.1 | Old relative to Node 23; align with the chosen Node LTS |
| Angular CLI | installed globally | version to be pinned per project |
| Python | **3.14.10** (installed 2026-11-27, per-user from python.org, signature verified; `py` launcher included) | winget is blocked by group policy on this machine |
| Container runtime | **Podman 5.4.2** (rootless, WSL machine `podman-machine-default`, 4 CPU / 2 GiB) + **podman-compose 1.6.0** (pip, provider for `podman compose`) | Replaces Docker ([ADR-0002](../architecture/decisions/ADR-0002-podman-container-runtime.md)). Verified: compose `healthcheck`, `depends_on: condition: service_healthy`, service-name DNS. **`up --wait` hung**; poll health instead. Consider raising machine memory for the full stack |
| Git | 2.41.0 | OK |
| ModusToolbox / DEEPCRAFT Studio | not checked (hardware tooling) | embedded-engineer verifies at hardware spike |

## Upstream versions observed (web, 2026-11-27)

| Technology | Observation | Source |
|---|---|---|
| Angular | latest stable 22.2.x (released 2026-11-06); Signal Forms, Angular Aria and `resource`/`httpResource` promoted to stable in v22 | https://angular.dev, version tracker |
| .NET / ASP.NET Core / EF Core | .NET 10 LTS line | https://learn.microsoft.com/dotnet/ |
| PSoC Edge E84 Evaluation Kit | microphone, IMU, XENSIV radar, 4.3" touch display, USB camera module, AIROC Wi-Fi/BT; DEEPCRAFT streaming firmware and ML code examples available | https://documentation.infineon.com/psocedge/ , https://developer.imagimob.com/ |

## Rules

- Do not rely on a version-specific API unless the project files pin that version and the official docs for that version confirm it.
- Upgrading a major framework version is an architecture decision (ADR).
