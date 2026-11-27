---
name: ci-cd
description: GitHub Actions pipeline design for a multi-component repository - triggers, least-privilege permissions, pinned actions, caching, per-component build/lint/test jobs (.NET, Angular, Python, firmware when the toolchain is available), contract validation, dependency and vulnerability scanning, container image builds, required status checks mapped to quality gates, and secrets/environment handling with approval-gated deployment. Use when creating or changing workflows under .github/workflows, when a required check is missing or flaky, when adding a component to CI, or when deterministic gate enforcement must be configured.
argument-hint: <workflow or component>
---

# CI/CD with GitHub Actions

## Purpose

Turn the quality gates into deterministic, automated checks that run on every change, so that "green" means the same thing for every contributor and agent. Pipelines are secure by default and never deploy without explicit approval.

## When to use

- `devops-engineer` creates or modifies `.github/workflows/*.yml`.
- A component (backend, frontend, simulator, firmware, contracts) is added or its build/test command changes.
- A required check is missing, slow or flaky; branch protection must map to gates.
- Do not use for: container/compose design (`container-deployment`), choosing dependencies (`dependency-management`), release readiness judgement (`release-validation`).

## Prerequisites

- Exact local build/lint/test commands per component (from the repo and completion reports).
- Gate definitions in [quality-gates.md](../../../docs/engineering/quality-gates.md) and enforcement rules in [enforcement.md](../../../docs/engineering/enforcement.md).
- Action pinning policy (major tag vs full SHA) from [engineering-standards.md](../../../docs/engineering/engineering-standards.md); if absent, use full commit SHAs with a version comment and record the assumption.
- Toolchain versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md), read from repo files (`global.json`, `.nvmrc`/`package.json` engines, `pyproject.toml`) rather than duplicated.

## Procedure

1. **Triggers:** `pull_request` and `push` to protected branches; path filters only if every required check still reports (use a no-op job or always-run gate job); `workflow_dispatch` for manual runs. Avoid `pull_request_target` for untrusted code.
2. **Permissions:** set `permissions: contents: read` at workflow level; grant extra scopes (e.g. `security-events: write`, `packages: write`) only on the job that needs them.
3. **Pin actions** per policy; use only official or vetted actions; enable Dependabot for `github-actions`.
4. **Concurrency:** `concurrency: { group: ${{ github.workflow }}-${{ github.ref }}, cancel-in-progress: true }` for PR workflows.
5. **One job per component**, each reproducing local commands:
   - .NET: restore (locked mode if lockfiles used), `dotnet build --no-restore -warnaserror` per policy, `dotnet format --verify-no-changes`, `dotnet test` with unit and integration categories (GitHub-hosted Ubuntu runners provide Podman; verify with `podman --version` in the job and install podman-compose via pip when compose is needed).
   - Angular: `npm ci`, lint, unit tests in CI/headless mode, production build (enforces bundle budgets).
   - Python: install from lock/hashes, `ruff check`, `ruff format --check`, `mypy` if configured, `pytest`.
   - Firmware: build only if the toolchain is installable in CI; otherwise document the gap in the pipeline README and report firmware build `NOT_RUN` in CI.
   - Contracts: validate schemas and shared fixtures (both .NET and Python consumers).
   - E2E: compose stack + browser tests, uploading traces/reports as artifacts.
6. **Caching:** use the setup actions' built-in caches (NuGet, npm, pip/uv) keyed on lockfiles; never cache build outputs across untrusted branches.
7. **Security scanning:** dependency vulnerability scan per ecosystem (see `dependency-management`), optional code scanning, image scan after the image build; fail on agreed severities.
8. **Image build:** build images with `podman build` (or `buildah`) using the repository Containerfiles; push only from protected branches to an approved registry with human approval.
9. **Gate job:** a final `gate` job `needs:` all required jobs; map in branch protection — Gate C (build, lint, unit, format), Gate E (integration, E2E), Gate F (contract, compose startup). Record the mapping in [enforcement.md](../../../docs/engineering/enforcement.md) via the orchestrator.
10. **Secrets:** use repository/environment secrets; never echo them; no secrets for PRs from forks.
11. **Deployment:** any deploy job uses a GitHub `environment` with required reviewers; no deploy job is added without a human-approved requirement.
12. **Validate** the workflow (see Verification) and report actual run links.

## Engineering checklist

- [ ] Workflow-level `permissions` is read-only; extra scopes are job-scoped.
- [ ] All actions pinned per policy; no `@main`/`@master`.
- [ ] Every component's build, lint and tests run; firmware gap documented if applicable.
- [ ] No `continue-on-error`, `|| true`, skipped tests or filters that hide failures.
- [ ] Caches keyed on lockfiles.
- [ ] Required checks mapped to Gates C/E/F.
- [ ] No deploy without an approval-protected environment.

## Common mistakes

- Making the pipeline green by excluding failing tests → fix or quarantine with `DEF-###` per `automated-testing`.
- `permissions: write-all` or default token permissions → explicit least privilege.
- Path filters that leave a required check "pending" forever → always-reporting gate job.
- CI commands differing from local commands → same scripts locally and in CI.
- `npm install` in CI → `npm ci` against the lockfile.
- Secrets printed in debug steps → mask and never echo.
- Integration tests silently skipped because a container runtime was assumed absent → verify Podman in the job and fail if broker tests did not run.

## Output contract

- Workflow files in `.github/workflows/`, Dependabot config in `.github/dependabot.yml` (with `dependency-management`).
- Completion report ([completion-report.md](../../../docs/templates/completion-report.md)) listing: workflows changed, job → gate mapping, run URL(s) and per-job result `PASSED` | `FAILED` | `NOT_RUN`, documented gaps.
- Branch protection changes are requested from the human owner, not applied silently.

## Verification

- Lint workflows with `actionlint` if available (else report `NOT_RUN`).
- A PR run shows every job executed with expected results; a deliberately failing test makes the gate job fail.
- Inspect the run log to confirm the test counts match local runs.

## References

- https://docs.github.com/actions
- https://docs.github.com/actions/security-for-github-actions/security-guides/security-hardening-for-github-actions
- https://docs.github.com/actions/writing-workflows/workflow-syntax-for-github-actions
- https://docs.github.com/actions/deployment/targeting-different-environments/using-environments-for-deployment
- https://docs.github.com/code-security/dependabot
- [quality-gates.md](../../../docs/engineering/quality-gates.md)
- [enforcement.md](../../../docs/engineering/enforcement.md)
