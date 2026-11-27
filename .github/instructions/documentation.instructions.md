---
name: 'Documentation'
description: 'Conventions for Markdown documentation, templates, delivery state and agent customization files.'
applyTo: '**/*.md'
---
# Documentation conventions

**General**
- Write for a reader who joins mid-project: purpose first, then decisions, then details. Concise; no filler or marketing language.
- Use relative links between repository files; link instead of duplicating content.
- Diagrams in Mermaid inside Markdown so they are diffable.
- Dates in ISO 8601 (`2026-11-27`). Times in UTC unless stated.

**IDs and vocabulary**
- Use stable IDs and status/verdict vocabulary from [collaboration-protocol.md](../../docs/agents/collaboration-protocol.md). Never renumber; mark superseded items.

**Ownership**
- Edit only documentation you own per the protocol's documentation map; propose changes to other owners via the orchestrator.

**Evidence**
- Reports quote actual commands and result summaries; label hardware evidence class; never claim a result that was not observed.
- Do not store chat transcripts or private reasoning; store decisions, evidence and outcomes.

**Templates**
- Start from [docs/templates/](../../docs/templates/). Remove guidance comments when filling; keep section headings so documents stay comparable. Write `N/A — <reason>` instead of deleting required sections.

**Agent customization files** (`.github/agents`, `.github/skills`, `.github/instructions`, `.github/prompts`)
- Use only frontmatter properties verified for the Copilot harness (see [invocation-guide.md](../../docs/agents/invocation-guide.md#verified-capabilities)).
- Skill `name` equals its folder name. Keep always-loaded instructions short; put procedures in skills.
- Run `node scripts/validate-agent-ecosystem.mjs` after changes.
