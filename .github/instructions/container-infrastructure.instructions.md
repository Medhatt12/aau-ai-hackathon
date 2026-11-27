---
name: 'Containers and infrastructure'
description: 'Conventions for Containerfiles/Dockerfiles, Compose files run with Podman, GitHub Actions workflows and environment configuration.'
applyTo: '**/Containerfile, **/Containerfile.*, **/Dockerfile, **/Dockerfile.*, **/*.dockerfile, **/compose*.yaml, **/compose*.yml, **/docker-compose*.yml, **/docker-compose*.yaml, **/.containerignore, **/.dockerignore, .github/workflows/**, **/.env.example, **/mosquitto*.conf'
---
# Container and infrastructure conventions

Procedures: `container-deployment`, `ci-cd`, `dependency-management` skills. Owner: `devops-engineer`. Decision: [ADR-0002](../../docs/architecture/decisions/ADR-0002-podman-container-runtime.md).

**Runtime**
- The container runtime is **Podman** (rootless), and `podman compose` uses the **podman-compose** provider. Use `podman` and `podman compose` commands in scripts and docs, not `docker`.
- Files stay OCI/Compose-spec portable. Don't use Docker-only features without an ADR.

**Image files**
- `Containerfile` (or `Dockerfile` if the repo already uses it), multi-stage, non-root user with a fixed UID, minimal runtime image.
- Base images are **fully qualified** (`docker.io/library/...`, `mcr.microsoft.com/...`) with explicit version tags. Pin by digest in the production-hardening profile. Never use `latest`.
- An ignore file (`.containerignore`/`.dockerignore`) excludes build output, secrets and `.git`.

**Compose**
- One `compose.yaml` for the integrated local stack, with optional `profiles` (e.g. `simulator`, `tools`).
- Every long-running service has a `healthcheck`. Dependents use `depends_on` with `condition: service_healthy`.
- Don't rely on `up --wait`; poll health status.
- Named volumes for data. Use `:U` (or a UID-aligned image) when a non-root container must write to a volume under rootless Podman.
- Configuration through environment variables, with a committed `.env.example`; real `.env` files are git-ignored.
- A broker may allow anonymous access only on the local development network, and that must be documented as development-only.

**GitHub Actions**
- Top-level `permissions:` with least privilege (default `contents: read`).
- Pin actions to at least a major version tag; use the full SHA in the production-hardening profile.
- Mandatory gates (build, tests, lint/format, contract validation, vulnerability scan) never use `continue-on-error: true`.
- Secrets only via GitHub secrets/environments; never echo them. No `pull_request_target` that checks out untrusted code.
- No deployment jobs without a protected environment that requires human approval.
- Container jobs use the runner's Podman and install podman-compose via pip. Verify both versions in the job log.

**Scope control**
- No Kubernetes, cloud resources, paid services or public exposure without a demonstrated requirement and human approval.

**Verification**
- Report the actual build/start commands and per-service health. Report `NOT_RUN` if the runtime or Podman machine is unavailable.
