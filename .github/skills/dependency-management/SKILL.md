---
name: dependency-management
description: Governs third-party dependencies across .NET, npm and Python - justification before adding (need, built-in alternatives, maintenance health, license, size, security history), recording decisions, committed lockfiles, controlled version updates, vulnerability scanning commands, Dependabot configuration and removal of unused packages. Use when adding, upgrading or removing a package, when a vulnerability advisory affects the project, when configuring Dependabot, or when a reviewer questions a new dependency.
argument-hint: <package name or ecosystem>
---

# Dependency Management

## Purpose

Keep the dependency graph small, justified, reproducible and free of known vulnerabilities. Every dependency is a long-term maintenance and security liability, so it must earn its place.

## When to use

- Any agent wants to add a NuGet, npm or Python package, a container base image or a GitHub Action.
- Updating versions (routine or security-driven); handling an advisory.
- Configuring `.github/dependabot.yml` (`devops-engineer`).
- `code-reviewer` / `security-engineer` evaluate a new dependency.
- Do not use for: firmware SDK/toolchain selection (ADR by `architect` with `embedded-engineer`), CI design (`ci-cd`).

## Prerequisites

- Current manifests and lockfiles; versions per [technology-baseline.md](../../../docs/engineering/technology-baseline.md).
- License policy from [engineering-standards.md](../../../docs/engineering/engineering-standards.md); if absent, assume permissive licenses (MIT, Apache-2.0, BSD) are acceptable and copyleft needs human approval — record the assumption.
- Network access to registries for audit commands; otherwise audits are `NOT_RUN`.

## Procedure

1. **Check built-ins first.** Can the framework or standard library do it (e.g. `System.Text.Json`, `TimeProvider`, ASP.NET Core rate limiting, Angular `HttpClient`/signals, Python `dataclasses`/`asyncio`)? If yes, do not add a package.
2. **Evaluate the candidate** and record:
   - Need: the AC or ADR it serves.
   - Alternatives considered (incl. built-in) and why rejected.
   - Maintenance health: recent releases, open issue responsiveness, maintainers count.
   - License and compatibility.
   - Size/transitive footprint (frontend bundle impact; transitive count).
   - Security history: past advisories and how fast they were fixed.
3. **Decide the record:** small, local dependency → completion report section "Dependencies added". Significant (framework, cross-cutting, runtime infrastructure, copyleft, security-relevant) → request an ADR from `architect` using [adr.md](../../../docs/templates/adr.md) before merging.
4. **Add with the package manager** (`dotnet add package`, `npm install <pkg>` / `--save-dev`, `uv add` or the repo's Python tool); never hand-edit lockfiles.
5. **Commit lockfiles:** `package-lock.json` always; `packages.lock.json` if the repo enables `RestorePackagesWithLockFile`; `uv.lock` or `requirements*.txt` with hashes per repo convention. CI restores in locked mode (`npm ci`, `dotnet restore --locked-mode`, hash-checked pip install).
6. **Scan for vulnerabilities:**
   - `dotnet list package --vulnerable --include-transitive`
   - `npm audit --omit=dev` (runtime) and `npm audit` (full, informational)
   - `pip-audit` (against the lock/requirements)
   Report `CRITICAL`/`HIGH` advisories to `security-engineer`.
7. **Update versions deliberately:** one ecosystem/group per change; read release notes for breaking changes; run the full relevant test suites; patch/minor may be batched, majors are separate changes with their own review.
8. **Configure Dependabot** (`.github/dependabot.yml`): ecosystems `nuget`, `npm`, `pip`/`uv` as supported, `github-actions`, `docker`; correct `directory` per component; weekly schedule; grouping of minor/patch; Dependabot PRs go through the normal review and CI gates.
9. **Remove unused dependencies** when code stops using them; verify with build/tests and tooling (e.g. `npx depcheck`, IDE unused-reference analysis) and update lockfiles.

## Engineering checklist

- [ ] Built-in alternative evaluated and rejected with reason.
- [ ] License, maintenance and security history recorded for each new dependency.
- [ ] ADR requested for significant dependencies.
- [ ] Lockfiles updated by the tool and committed; CI uses locked restore.
- [ ] Vulnerability scans run for every touched ecosystem with actual output.
- [ ] No unused packages left after the change.

## Common mistakes

- Adding a utility library for one helper function → write the small function or use built-ins.
- Runtime package installed as dev dependency (or vice versa) → correct `--save-dev`/`PrivateAssets` usage.
- Ignoring transitive vulnerabilities → always `--include-transitive`.
- `npm audit fix --force` blindly → may introduce breaking majors; review each change.
- Floating versions (`*`, `latest`, unbounded ranges) → explicit versions with lockfiles.
- Merging a Dependabot major bump because CI is green without reading release notes → review breaking changes.

## Output contract

- Updated manifests and lockfiles; `.github/dependabot.yml` when configured.
- Completion report ([completion-report.md](../../../docs/templates/completion-report.md)) "Dependencies" section: package, version, ecosystem, justification, license, alternatives, scan command + result (`PASSED` | `FAILED` | `NOT_RUN`).
- ADR link (`ADR-####`) for significant additions; advisories without a fix recorded via orchestrator as `RISK-###` ([risk-register.md](../../../docs/templates/risk-register.md)).

## Verification

- Clean restore in locked mode succeeds (`npm ci`, `dotnet restore --locked-mode` if lockfiles enabled).
- Scan commands report no unaccepted `HIGH`/`CRITICAL` advisories.
- `git diff` shows lockfile changes consistent with manifest changes only.

## References

- https://docs.github.com/code-security/dependabot
- https://learn.microsoft.com/nuget/consume-packages/package-references-in-project-files
- https://learn.microsoft.com/dotnet/core/tools/dotnet-list-package
- https://docs.npmjs.com/cli/commands/npm-audit
- https://docs.npmjs.com/cli/commands/npm-ci
- https://pypi.org/project/pip-audit/
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
