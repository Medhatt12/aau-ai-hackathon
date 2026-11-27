# Agent Responsibility Matrix (RACI)

R = Responsible (does the work) · A = Accountable (decides/approves) · C = Consulted · I = Informed. Human = human project owner.

| Activity | Orch | PO | Arch | UX | .NET | Ang | DB | Emb | AI | IoT | Py | DevOps | Sec | QA | Rev | Int | Human |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Product vision, roadmap | C | R/A | C | C | | | | C | C | | | | | | | | A (vision changes) |
| Backlog, stories, AC, priority | I | R/A | C | C | | | | | | | | | | C | | | I |
| Significant scope change | R | R | C | C | | | | | | | | | | | | | **A** |
| Architecture, module boundaries, ADRs | I | C | R/A | | C | C | C | C | C | C | | C | C | | | | A (irreversible) |
| Integration contracts | I | | A | | C | C | | C | | R | C | | C | C | | C | |
| UX specs, design system | I | C | C | R/A | | C | | | | | | | | | | | |
| Backend implementation | A* | | C | | R | | C | | | C | | | | | | | |
| Frontend implementation | A* | | C | C | | R | | | | | | | | | | | |
| Schema and migrations | A* | | C | | C | | R | | | | | | | | | | A (destructive) |
| Firmware and sensors | A* | | C | | | | | R | C | C | | | | | | | |
| Edge AI models | A* | C | C | | | | | C | R | | | | C | | | | |
| Device ingestion/commands | A* | | C | | C | | | C | | R | C | | | | | | |
| Simulator and tooling | A* | | | | | | | | | C | R | | | C | | | |
| CI/CD, containers, environments | A* | | C | | | | | | | | | R | C | C | | C | A (external deploy) |
| Threat model, security review | I | | C | | | | | | | | | | R/A | | | | A (risk acceptance) |
| Code review | I | | C | | | | | | | | | | C | | R/A | | |
| UX review | I | | | R/A | | | | | | | | | | | | | |
| Functional verification (QA) | I | C | | | | | | | | | | | | R/A | | | |
| Integration / release readiness | I | | C | | | | | | | | | C | | C | | R/A | |
| Product acceptance | I | R/A | | | | | | | | | | | | | | | I |
| Delivery state, gates, coordination | R/A | C | | | | | | | | | | | | | | | I |
| Destructive ops, commit/push/deploy | | | | | | | | | | | | | | | | | **A** |

\* The orchestrator is accountable for coordination and gate enforcement of the activity, not for its technical content; the specialist remains responsible for quality of the work.

Gate evidence ownership: A — PO · B — Architect · C — Developers · D — Reviewer/Security/UX · E — QA · F — Integration · G — PO. Gate decisions — Orchestrator (G: PO).
