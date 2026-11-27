# ADR-0002: Podman as the container runtime

| Field | Value |
|---|---|
| Status | Accepted |
| Date | 2026-11-27 |
| Deciders | human project owner (instruction: "instead of docker use podman") |
| Related | [technology-baseline.md](../../engineering/technology-baseline.md), [container-deployment skill](../../../.github/skills/container-deployment/SKILL.md), [container-infrastructure instructions](../../../.github/instructions/container-infrastructure.instructions.md) |

## Context
The integrated local stack (frontend, backend, Mosquitto, simulator) needs a container runtime. Docker is not installed on the development machine. Podman 5.4.2 is already installed, with a running WSL-based machine. The project owner directed using Podman instead of Docker.

## Options considered
| Option | Pros | Cons |
|---|---|---|
| A. Podman (rootless) + podman-compose (chosen) | Already installed; daemonless and rootless by default; no Docker Desktop licensing questions; reads OCI images, Containerfiles/Dockerfiles and Compose files | podman-compose implements only part of the Compose spec (`up --wait` hung in our test); Testcontainers needs Docker-API socket configuration; rootless volume permissions need care |
| B. Docker Engine/Desktop + Compose v2 | Most complete Compose implementation; default for Testcontainers | Not installed; rejected by the project owner |
| C. Podman + Docker Compose v2 binary as the provider | Fuller Compose support | Additional binary and Docker-API socket setup; not needed yet |

## Decision
Use Podman with podman-compose as the `podman compose` provider. Keep all artifacts standard (OCI images, Containerfile/Dockerfile syntax, Compose specification) so the runtime can be swapped without rewriting them. Use fully qualified image names. Verify startup by polling health status, not by `up --wait`.

## Consequences
- Positive: no new installation; rootless containers by default; portable artifacts.
- Negative: Compose feature gaps must be checked per feature. Testcontainers-based integration tests need `DOCKER_HOST` pointed at the Podman API (still to be verified in Iteration 0).
- Revisit (option C) if podman-compose blocks a required Compose feature.

## Verification
Verified on 2026-11-27 with a two-service Mosquitto stack: a `healthcheck` reached `healthy`; a dependent service gated with `condition: service_healthy` started afterwards, reached `broker` by service name and exited 0. `podman compose up -d --wait` did not return and was stopped.
