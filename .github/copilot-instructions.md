# Repository instructions for all agents

These rules apply to every Copilot agent and chat in this repository. Role-specific behavior lives in [.github/agents/](agents/), procedures in [.github/skills/](skills/), technology conventions in [.github/instructions/](instructions/), and governance detail in [docs/](../docs/README.md).

## Project overview

**SpacePulse** is an intelligent space management platform built for an Infineon hackathon: room booking, real-time occupancy detection with Infineon PSoC Edge E84 hardware and embedded AI, MQTT device communication, ghost-booking detection and automated release, room energy optimization, sustainability analytics, gamification (positive rewards and negative penalties), Smart Room Match, AI Lost & Found, Live Quiet Zones, real-time dashboards, and a device simulator.

- Product context: [docs/product/product-brief.md](../docs/product/product-brief.md). Approved scope lives in `docs/product/backlog.md` once created by the product-owner.
- Proposed stack (verify versions in [technology-baseline.md](../docs/engineering/technology-baseline.md) and in project files before relying on version-specific APIs): Angular + TypeScript + Tailwind (frontend), ASP.NET Core modular monolith + EF Core + SQLite + SignalR + MQTTnet (backend), PSoC Edge E84 + ModusToolbox + DEEPCRAFT Studio (hardware), Mosquitto + Python simulator (IoT), Podman + Compose specification + GitHub Actions (infrastructure).
- Current delivery state: [docs/delivery/CURRENT_STATE.md](../docs/delivery/CURRENT_STATE.md). Read it before starting delivery work.

## Engineering principles

- Simplicity first. Cohesive modules, explicit interfaces, clear ownership, secure defaults, observable behavior, documented decisions.
- Avoid premature abstraction, speculative extensibility, unnecessary microservices or patterns, duplicate business logic, and dependencies without justification.
- Deliver **integrated vertical slices**: UI + API + domain logic + persistence + authorization + validation + tests + demonstrable workflow. A single implemented layer is not a completed feature. Technical enablers are allowed but must have executable verification and must not be reported as user features.
- Modular monolith for the MVP. Modules own their data; other modules use the module's public API or events, never its tables.
- Business-critical validation and authorization are enforced on the backend.
- Missing or stale sensor data is `unknown`, never `false`, `free` or `0`.

## Mandatory rules

1. Never fabricate implementation results, test results, approvals, or hardware capabilities.
2. Never ignore a failing build or test; never disable, skip or weaken tests to get a green pipeline.
3. Never silently bypass or redefine acceptance criteria.
4. Never silently replace a real integration with a mock. Demo/mock modes must be explicit and labeled.
5. Never commit secrets, tokens, keys or credentials. Use environment variables and `.env.example` files.
6. Never introduce unrelated changes and never overwrite or discard unrelated user changes.
7. Never perform destructive operations (deleting data, dropping databases, `git reset --hard`, force-push, history rewrite, deleting branches) without explicit human authorization.
8. Never commit, push, merge, publish, or deploy externally unless the human explicitly asked for it in the current task.
9. Never mark incomplete work as complete; never conceal known defects.
10. Never weaken security or privacy controls to simplify development.
11. Never present simulated or remote hardware evidence as physical hardware evidence.

When information is missing: inspect the repository and documentation first. If a reversible, low-risk decision is needed, record the assumption (in the completion report and, for delivery work, as `DEC-###`) and continue. Escalate high-impact, irreversible, or product-defining decisions to the human project owner.

## Security and privacy

- Authenticate users and devices; authorize every endpoint, hub method and MQTT topic; enforce organization (tenant) isolation in queries.
- Validate all input at trust boundaries (HTTP, SignalR, MQTT payloads against their contract schema).
- Do not log secrets or personal data. Store only what the feature needs; define retention for telemetry.
- No facial recognition, no unnecessary surveillance, no transmission or storage of raw audio or video. Devices send derived results only.
- The hardware prototype must not control mains-powered equipment or building safety systems.

## Testing and verification

- Every acceptance criterion maps to at least one automated test or an explicitly documented manual verification.
- Run the smallest relevant checks continuously; run the regression suite before declaring an increment integrated.
- Report actual commands and actual results. Unexecuted checks are `NOT_RUN` with a reason.
- An agent's statement that code is correct does not replace executable verification.

## Documentation

- Keep docs concise and current. Update affected docs in the same change as the code.
- Use stable IDs and templates from [docs/templates/](../docs/templates/). Use Mermaid for diagrams.
- Record decisions, evidence and outcomes; do not store private reasoning or chat transcripts.

## Agent collaboration

- Follow [collaboration-protocol.md](../docs/agents/collaboration-protocol.md): identifiers, status vocabulary (`NOT_STARTED`, `IN_PROGRESS`, `READY_FOR_REVIEW`, `CHANGES_REQUIRED`, `VERIFIED`, `ACCEPTED`, `BLOCKED`, `DONE`), work assignment and completion report formats, review loop (max 3 correction cycles), conflict resolution.
- The `orchestrator` is the only agent that delegates to other agents. Specialists do not spawn agents.
- Developers do not approve their own work. Review, QA, security and integration verdicts come from independent agents.
- Write only within your assigned scope and documentation ownership area.

## Definition of Ready and Definition of Done

Apply proportionally to risk ([delivery-modes.md](../docs/engineering/delivery-modes.md)).

- **Ready** ([definition-of-ready.md](../docs/engineering/definition-of-ready.md)): objective and value clear; measurable acceptance criteria; scope and out-of-scope defined; dependencies, design and architecture inputs available; environment limitations documented; sliceable into increments.
- **Done** ([definition-of-done.md](../docs/engineering/definition-of-done.md)): implemented and integrated; acceptance criteria satisfied; relevant tests implemented and passing; builds succeed; independent review complete with mandatory findings resolved; security and UX requirements met; startup and end-to-end workflow verified; docs updated; Product Owner acceptance recorded; delivery state updated; demonstration available.
- Quality gates A–G: [quality-gates.md](../docs/engineering/quality-gates.md).

## Feature delivery lifecycle

Product readiness → architecture readiness (when needed) → UX readiness (user-facing) → implementation planning → implementation → independent review (code, plus security/UX when applicable) → QA verification → integration validation → product acceptance → iteration closure. Owned by the `orchestrator`; see the `feature-delivery` skill.

## Git collaboration

Small coherent changes, feature branches where appropriate, review before integration, preserve user changes, resolve conflicts carefully, never force-push. Isolated worktrees for concurrent edits when supported and authorized; otherwise sequential execution. Details: [git-collaboration.md](../docs/engineering/git-collaboration.md).

## Incomplete work

If work cannot be finished: stop at a consistent state, leave the build green or clearly marked, set status `BLOCKED` or `IN_PROGRESS` (never `DONE`), and report what was done, what remains, the blocker, and the recommended next action.
