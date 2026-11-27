# Skill Authoring Standard

Skills live in `.github/skills/<skill-name>/SKILL.md` (verified Copilot harness location). A skill is a **reusable, project-independent workflow or engineering procedure**. Project-specific facts (SpacePulse business rules, chosen topics, room types) belong in `docs/` and `.github/copilot-instructions.md`, not in skills. Skills may use SpacePulse as a short illustrative example.

## Frontmatter (only verified properties)

```yaml
---
name: <skill-name>            # required; lowercase letters, digits, hyphens; == directory name; <= 64 chars
description: <what + when>    # required; <= 1024 chars; must contain "Use when" trigger conditions
argument-hint: <optional>     # optional; hint for slash-command use
user-invocable: <bool>        # optional; default true (shows as /slash command)
disable-model-invocation: <bool>  # optional; default false (auto-load by relevance)
---
```

Do not add any other property. Do not use `context: fork` (experimental, requires a non-default setting).

## Required body sections (in this order)

1. `# <Title>`
2. `## Purpose` — the problem the skill solves (2–4 sentences).
3. `## When to use` — bullet triggers; also "Do not use for" with the correct alternative skill.
4. `## Prerequisites` — inputs, documents, tools; what to do if missing (inspect evidence first; record assumption; escalate if high impact).
5. `## Procedure` — numbered, ordered, concrete steps. Each step produces something checkable.
6. `## Engineering checklist` — `- [ ]` items that are objectively verifiable.
7. `## Common mistakes` — anti-patterns specific to this skill, each with the correction.
8. `## Output contract` — exact deliverables: file paths (see the documentation map in [collaboration-protocol.md](collaboration-protocol.md#9-repository-documentation-map)), template to use, required fields, status/verdict vocabulary.
9. `## Verification` — how to prove the skill was executed correctly (commands, evidence, reviewer checks).
10. `## References` — official documentation URLs that you are confident exist (prefer vendor root docs pages), repository docs via relative links (`../../../docs/...`), and supporting files in the skill folder.

## Quality rules

- Actionable over generic. Every line should change behavior; delete platitudes ("write clean code").
- Target 80–160 lines. Move long reference material into `references/*.md` or `templates/*` inside the skill folder and link it with a relative path; it is loaded only when referenced (progressive disclosure).
- Use the shared vocabulary from [collaboration-protocol.md](collaboration-protocol.md): statuses, verdicts, severities, IDs, evidence classes (`HW-PHYSICAL`, `HW-REMOTE`, `SIMULATED`).
- Use repository templates from [docs/templates/](../templates/) rather than redefining their structure.
- Never instruct an agent to fabricate results, assume hardware capabilities, disable tests, or weaken security.
- Do not pin framework versions inside skills. State "verify the version used by the repository (project files/lockfiles) and consult the official docs for that version". Version baselines live in [technology-baseline.md](../engineering/technology-baseline.md).
- Do not reference tools by internal names. Describe actions ("run the test command", "search the codebase").
- Name the agents that typically use the skill using their exact agent names: `orchestrator`, `product-owner`, `architect`, `ux-designer`, `dotnet-developer`, `angular-developer`, `database-engineer`, `embedded-engineer`, `edge-ai-engineer`, `iot-engineer`, `python-developer`, `devops-engineer`, `security-engineer`, `qa-engineer`, `code-reviewer`, `integration-engineer`.

## Adding or changing a skill

1. Check [skill-catalog.md](skill-catalog.md) for an existing skill that covers the need; extend rather than duplicate.
2. Create the folder and `SKILL.md` following this standard.
3. Add the skill to [skill-catalog.md](skill-catalog.md) with its primary agents.
4. Run `node scripts/validate-agent-ecosystem.mjs` and fix all errors.
