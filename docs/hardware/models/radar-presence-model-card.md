# Model Card: radar-presence (DRAFT)

Status: DRAFT — **not built, not evaluated**. Every measured value is `NOT_RUN`. See [edge-ai-feasibility.md](edge-ai-feasibility.md) §3.

## Identity

| Field | Value |
|---|---|
| Model ID / version | `radar-presence` / `0.0.0-draft` |
| Artifact hash (SHA-256) | NOT_RUN (no artifact) |
| Feature / stories | FEAT-005, US-015 (feeds FEAT-003, FEAT-004, FEAT-007) |
| Owner | `edge-ai-engineer` (integration with `embedded-engineer`) |
| Tooling + versions | Vendor radar presence library / ModusToolbox example — UNVERIFIED (https://github.com/Infineon); DEEPCRAFT Studio only if DSP fails (https://developer.imagimob.com/) |
| Target kit / core | PSoC Edge E84 eval kit; CPU core (M55 or M33); NPU not required — UNVERIFIED |

## Intended use and limits

- Decision driven by the output: room-level `occupied`/`vacant`/`unknown` → live status, ghost-booking verification (BR-012), Eco/Comfort (BR-024).
- Out-of-scope uses: people counting, identifying or tracking individuals, vital-sign monitoring, use as safety/security sensor.
- ML-vs-DSP decision: deterministic/vendor algorithm first; custom ML only if baseline fails US-015-AC1/AC2 on target. Baseline result: NOT_RUN.

## Requirements

| Item | Target | Measured | Evidence class | Log |
|---|---|---|---|---|
| Classes | `occupied`, `vacant`, `unknown` (warm-up/fault) | NOT_RUN | — | — |
| Enter latency (person in → UI) | ≤ 3 s p95, ≥ 20 trials (US-015-AC1) | NOT_RUN | HW-PHYSICAL | — |
| Vacancy timeout | 30 s initial, ≤ 60 s (US-015-AC2) | NOT_RUN | HW-PHYSICAL | — |
| On-device decision latency | ≤ 1 s per frame batch | NOT_RUN | — | — |
| RAM / flash | ≤ 64 KB / ≤ 128 KB (budget) | NOT_RUN | — | — |
| Power / duty cycle | Mains-powered kit; not constrained for MVP | NOT_RUN | — | — |
| Still-seated false-vacant rate | 0 transitions in ≥ 10 min still-seated sessions (proposed) | NOT_RUN | — | — |

## Data

- Sources: radar-derived features/scores only (no raw frames leave the kit; no camera ground truth). Rooms ≥ 2, sessions ≥ 4, consenting team members only.
- Consent: written note in team log before capture; data on team dev PC only, deleted at hackathon end.
- Labeling: manual enter/leave timestamps (tap log); guideline TBD.
- Split manifest: tune on room A / day 1; test on room B / day 2 (no session in both).

## Evaluation

- Float vs quantized: N/A for DSP; required only if ML fallback is used. NOT_RUN.
- On-target confusion matrix: NOT_RUN.
- FP/FN cost: false `vacant` → wrongful release/penalty/Eco while in use (high); false `occupied` → missed release, energy (low). Operating point biased to `occupied`.

## Runtime behavior

- Enter: score ≥ 0.6 for ≥ 1 s. Exit: score < 0.4 for 30 s. Min dwell in `occupied` 10 s. `unknown` during warm-up/baseline and sensor fault.
- Confidence: smoothed heuristic score (EMA), not a calibrated probability until evaluated.
- Published fields: `occupancy.state`, `occupancy.confidence`, `source:"physical"`; no `peopleBand`. Version via `softwareVersion`.
- Simulation fallback: simulator with `deviceId` `sim-*`, `source:"simulated"`, UI badge `SIMULATED`.

## Known limitations and risks

- Very still occupants may be missed; through-wall/door detection may cause false `occupied`.
- Fans, moving curtains, HVAC may add micro-motion noise.
- Vendor algorithm availability and its confidence output are UNVERIFIED.
