# Edge AI Models and On-Device Algorithms

Owner: `edge-ai-engineer`. Model cards and feasibility notes for on-device inference on the PSoC Edge E84 kit.

## Rules

- Every metric links to a stored evaluation log; unmeasured values are `NOT_RUN`. No accuracy claims without evaluation.
- Devices publish **derived results only** (BR-017, BR-030): no raw radar frames, audio or images, no people count (BR-017 v2).
- Every value carries its evidence class (BR-018). Simulated output is never presented as model output.
- Vendor capability claims (Infineon / DEEPCRAFT) are `UNVERIFIED` until confirmed on the kit or in official docs.

## Index

| Document | Use case | Status |
|---|---|---|
| [edge-ai-feasibility.md](edge-ai-feasibility.md) | ML vs DSP decision for presence, noise, forgotten items | DRAFT (INIT-T05) |
| [radar-presence-model-card.md](radar-presence-model-card.md) | Radar presence → occupancy (US-015) | DRAFT, NOT_RUN |

## Decisions at a glance

| Use case | Approach | Release |
|---|---|---|
| Presence / occupancy | Vendor radar presence algorithm / DSP + hysteresis (no custom ML) | MVP (conditional on hardware) |
| Noise level | DSP: A-weighted Leq per 10 s | Stretch (US-026) |
| Forgotten item | Simulated only; camera rejected; radar change = research | Out (US-029 WONT) |

Template: [.github/skills/embedded-ai/templates/model-card.md](../../../.github/skills/embedded-ai/templates/model-card.md).
