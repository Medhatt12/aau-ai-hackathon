# Model Card: <model name>

Path: `docs/hardware/models/<model>.md`. Every metric must link to a stored evaluation log; unmeasured values are written `NOT_RUN`.

## Identity

| Field | Value |
|---|---|
| Model ID / version | e.g. `occupancy-radar` / `1.2.0` |
| Artifact hash (SHA-256) | |
| Feature / stories | `FEAT-###`, `US-###` |
| Owner | `edge-ai-engineer` |
| Tooling + versions | (e.g. DEEPCRAFT Studio version, runtime library version) |
| Target kit / core | |

## Intended use and limits

- Decision driven by the output:
- Out-of-scope uses (e.g. identifying individuals):
- ML-vs-DSP decision and baseline result:

## Requirements

| Item | Target | Measured | Evidence class | Log |
|---|---|---|---|---|
| Classes (incl. `unknown`) | | | | |
| Inference latency | | | | |
| RAM / flash | | | | |
| Power / duty cycle | | | | |
| Min precision / recall per class | | | | |

## Data

- Sources, sessions, rooms, conditions, participant count:
- Consent reference and retention date; storage location (access-controlled):
- Labeling guideline link; inter-labeler agreement:
- Split manifest (session/room IDs per train/validation/test):

## Evaluation

- Float vs quantized (int8) metrics on the same test set:
- On-target confusion matrix (counts):
- FP/FN cost table and chosen operating point:

## Runtime behavior

- Confidence threshold, smoothing window, hysteresis (enter/exit), minimum dwell:
- Published payload fields (derived only):
- Simulation fallback behavior (`SIMULATED`):

## Known limitations and risks
