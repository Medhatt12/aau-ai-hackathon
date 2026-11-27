---
name: container-deployment
description: Containerization and local integrated deployment with an OCI container runtime (Podman in this repository; Docker-compatible formats) - secure multi-stage Containerfiles/Dockerfiles (non-root, pinned fully-qualified base images, ignore files, healthchecks) and a compose stack for frontend, backend, MQTT broker and device simulator with health-gated startup, named volumes, profiles, env files without committed secrets, rootless-volume permissions, startup verification and image scanning. Use when creating or changing a Containerfile/Dockerfile or compose file, when the integrated stack does not start, when adding a service to the local stack, or when preparing images for CI, release validation or a demo.
argument-hint: <service name or compose change>
---

# Container Deployment

## Purpose

Give every contributor and pipeline one reproducible command that starts the full integrated stack from secure, minimal images. Image and compose files follow the OCI and Compose specifications, so they stay runtime-portable. The repository's runtime is **Podman** (rootless) with **podman-compose** as the `podman compose` provider; see [technology-baseline.md](../../../docs/engineering/technology-baseline.md). The scope is local and CI execution only; external deployment needs a demonstrated requirement and human approval.

## When to use

- `devops-engineer` creates or changes Containerfiles, `compose.yaml` or `.env.example`.
- A specialist (`dotnet-developer`, `angular-developer`, `python-developer`, `iot-engineer`) adds configuration or a service the stack needs.
- `integration-engineer` cannot start the stack during `release-validation` or `demo-preparation`.
- Do not use for: pipeline design (`ci-cd`), dependency choices (`dependency-management`), Kubernetes or cloud manifests (only after an ADR establishes the requirement).

## Prerequisites

- Component build commands and runtime ports from the repo; image and base versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- Image pinning policy from [engineering-standards.md](../../../docs/engineering/engineering-standards.md). If there is none, pin specific version tags and record the assumption.
- Runtime available: `podman --version`, `podman compose version`. On Windows and macOS the VM must be running (`podman machine list` shows "Currently running"; otherwise `podman machine start`).

## Procedure

1. **Write multi-stage Containerfiles** (the file may be named `Containerfile` or `Dockerfile`; follow what the repo already uses). Use an SDK/build stage, then a minimal runtime stage. Copy dependency manifests and restore before copying source, so layers cache well.
2. **Harden images.** Run as non-root (`USER` with a fixed numeric UID). Keep secrets out of `ARG`, `ENV` and layers. Copy only required files, leave no package-manager caches, and `EXPOSE` the real port.
3. **Pin fully qualified base images**, e.g. `docker.io/library/eclipse-mosquitto:2.0.x` or `mcr.microsoft.com/dotnet/aspnet:<version>`. Podman may prompt or fail on short names, so never use them, and never use `latest`.
4. **Add an ignore file** (`.containerignore` or `.dockerignore`; Podman reads both) per build context, excluding `bin/`, `obj/`, `node_modules/`, `.git/`, `.env`, test results and local databases.
5. **Define health.** Use an HTTP health endpoint for the backend, a lightweight check for the frontend server, and `mosquitto_sub -t '$SYS/#' -C 1 -W 3` for the broker. Use a tool that exists in the runtime image. Add a compose `healthcheck` with `interval`, `timeout`, `retries` and `start_period`.
6. **Compose the stack** (`compose.yaml`) with services `frontend`, `backend`, `mosquitto` and `simulator`.
   - Gate startup with `depends_on` and `condition: service_healthy` (verified with podman-compose 1.6).
   - Use named volumes for SQLite data and broker persistence, and mount the broker config read-only.
   - Publish only the ports the host needs. Inside the stack, reach other services by service name (`mosquitto:1883`).
7. **Rootless volume permissions.** Containers run as non-root inside a rootless user namespace. If a non-root process can't write to a named volume, use the `:U` volume option (chown to the container user) or set a matching UID in the image. Don't make files world-writable or switch to root.
8. **Use profiles** for optional services (`simulator`, `tools`) so a plain `podman compose up` stays minimal.
9. **Configure via environment.** Commit `.env.example` with every variable and safe placeholder values; `.env` is git-ignored.
10. **Verify startup** (see Verification). Do not rely on `podman compose up --wait`: it hung during the baseline test. Poll health status instead (a script under `scripts/` once the stack exists). Document the exact commands for `docs/integration/` via the `integration-engineer`.
11. **Scan images** with an available scanner (e.g. `trivy image --image-src podman <img>`). Report `CRITICAL`/`HIGH` findings to the `security-engineer`. If no scanner is available, report `NOT_RUN`.
12. **Stop at the boundary.** No registry push, cloud deploy or Kubernetes manifests without a human-approved requirement.

## Engineering checklist

- [ ] Every Containerfile is multi-stage and non-root, uses fully qualified pinned base images (no `latest`) and has an ignore file.
- [ ] No secret values in Containerfiles, compose files or committed env files.
- [ ] Every long-running service has a healthcheck; dependents use `condition: service_healthy`.
- [ ] Persistent data lives on named volumes, and non-root write access is verified under rootless Podman.
- [ ] `podman compose down` keeps data; `down -v` resets it (destructive, requires confirmation).
- [ ] `.env.example` lists every variable the stack reads.
- [ ] A clean-checkout build and startup succeeds, with all services `healthy`.
- [ ] Image scan executed, or reported `NOT_RUN` with a reason.

## Common mistakes

- Short image names (`mosquitto:2`) → Podman short-name resolution prompts or fails; use `docker.io/library/eclipse-mosquitto:2...`.
- `depends_on: [backend]` without a condition → "container started" is not "service ready".
- Connecting to `localhost:1883` inside a container → use the service name.
- Permission denied on a volume under rootless Podman → `:U` or a UID-aligned image; never run as root to "fix" it.
- Using `--wait` in scripts → it can hang with podman-compose; poll health explicitly.
- Assuming Docker-only features (BuildKit-specific syntax, `docker scout`) → check that the Podman/Buildah equivalent exists, or record `NOT_RUN`.
- Forgetting to start the Podman machine on Windows/macOS → "cannot connect to Podman" errors.

## Output contract

- A Containerfile per component, an ignore file per build context, `compose.yaml`, `.env.example` and the broker config file.
- Completion report ([completion-report.md](../../../docs/templates/completion-report.md)) with the commands executed, per-service health status, scan results, and `PASSED` | `FAILED` | `NOT_RUN` per check.
- Startup instructions handed to the `integration-engineer` for `docs/integration/`.

## Verification

- `podman compose config` renders without errors.
- `podman compose --profile simulator up --build -d` exits 0.
- `podman compose ps` shows every long-running service `(healthy)` within the documented time; one-shot services exit 0.
- `podman inspect <container> --format '{{.State.Health.Status}}'` returns `healthy` for each service with a healthcheck.
- The backend health endpoint returns success, and simulator messages reach the backend (log line or API state).
- `podman compose exec backend id -u` returns a non-zero UID.
- `git ls-files -- '*.env' '.env'` returns nothing (only `.env.example` is tracked).

## References

- https://docs.podman.io/en/latest/
- https://docs.podman.io/en/latest/markdown/podman-compose.1.html
- https://github.com/containers/podman-compose
- https://compose-spec.io/
- https://docs.docker.com/build/building/best-practices/ (Containerfile practices apply equally to Podman/Buildah)
- https://mosquitto.org/documentation/
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
- [ADR-0002](../../../docs/architecture/decisions/ADR-0002-podman-container-runtime.md)
