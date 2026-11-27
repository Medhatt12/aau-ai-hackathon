---
name: embedded-ai
description: End-to-end procedure for on-device (edge) AI on microcontrollers - decide ML vs deterministic DSP first, define model requirements (classes, latency, memory, power, confidence thresholds), plan privacy-preserving data collection (e.g. DEEPCRAFT Studio streaming), label and split by session/location to avoid leakage, quantize (int8), evaluate on target with confusion matrices and per-use-case false positive/negative costs, apply thresholds and hysteresis, version models, publish only derived results with confidence, and document a model card. Use when proposing or building an occupancy, sound/noise, gesture, vision or anomaly classifier for an embedded device, collecting sensor training data, deploying or updating a model on target, or when anyone claims a model accuracy.
argument-hint: <use case e.g. occupancy|noise-class|object-left> [model name]
---

# Embedded AI

## Purpose

Edge ML features fail through leakage-inflated accuracy, unmeasured on-target behavior, and privacy shortcuts during data collection. This skill forces an explicit ML-vs-DSP decision, measurable requirements, honest evaluation recorded in a model card, and an on-device output that is derived, thresholded and confidence-tagged.

## When to use

- A feature needs classification/detection from sensor data on device (primary agent: `edge-ai-engineer`; with `embedded-engineer` for integration, `architect` for the decision).
- Collecting or labeling training data; training, quantizing, deploying or updating a model.
- Reviewing any accuracy, latency or power claim (`qa-engineer`, `code-reviewer`).
- Do not use for: raw sensor driver bring-up and signal semantics (use `sensor-integration`), toolchain/kit capability checks (use `infineon-psoc-development`), MQTT payload design (use `mqtt-integration`).

## Prerequisites

- Feature spec with the decision the output drives (`FEAT-###`, `US-###-AC<n>`) and the cost of a wrong decision.
- Verified sensor and ML runtime rows in `docs/hardware/capabilities.md`. If `UNVERIFIED`, stop and run `infineon-psoc-development` first.
- Tool versions (e.g. DEEPCRAFT Studio, ModusToolbox ML packages) from the repository/baseline; consult official docs for that version.
- Privacy constraints from `docs/security/` (e.g. no facial recognition, raw audio/video never leaves the device).

## Procedure

1. **Decide ML vs deterministic DSP.** Write down the simplest non-ML baseline (threshold on radar presence, RMS/dB level, band energy, motion count). Use ML only if the baseline cannot meet the requirement; record the decision (ADR via `architect` if architectural).
2. **Define model requirements:** class list incl. an explicit `unknown`/`other` class; input window and rate; max inference latency; RAM/flash budget; power/duty cycle; minimum per-class precision/recall; confidence threshold and hysteresis policy; update cadence.
3. **Cost analysis per use case.** Tabulate FP and FN consequences. Example: occupancy FN may release a booked room (high cost) → bias toward "occupied/unknown"; noise-class FP may mislabel a quiet zone (low cost); forgotten-object FP spams users (medium) → require persistence before alert. Choose operating thresholds from this table.
4. **Data collection plan.** Sources (e.g. DEEPCRAFT Studio streaming firmware to a local PC), sessions, rooms, people count, conditions (lighting, HVAC noise, empty/occupied), consent forms for participants, storage location with access control and retention date. Raw audio/video stays on the collection PC under consent; it is never sent to backend/cloud services or committed to git. No faces as a target class; avoid capturing identifiable faces where possible.
5. **Label** with written guidelines per class, double-label a sample and record agreement; mark ambiguous segments `unknown` rather than guessing.
6. **Split by session/location/person,** never by random window: test data comes from sessions (and ideally rooms) never seen in training. Record split manifest (session IDs per split) in the model card.
7. **Train and quantize.** Train, then quantize (typically int8) with a representative calibration set. Compare float vs quantized metrics on the same test set; record the delta.
8. **Evaluate on target.** Deploy to the kit, run the test set or live scripted sessions; record per-class confusion matrix, precision/recall, inference latency (measured with a timer), RAM/flash from the map file, and current draw if required. Label results `HW-PHYSICAL`/`HW-REMOTE`; desktop-only results are not on-target evidence.
9. **Post-processing on device.** Apply confidence threshold, temporal smoothing (majority vote / moving average over N windows), and hysteresis (separate enter/exit thresholds, minimum dwell time). Below threshold → `unknown`.
10. **Publish derived results only:** `{class, confidence, windowStart/End or timestamp, modelId, modelVersion}`. Never raw samples, spectrograms or frames over the network.
11. **Version models.** `modelId` + semantic version + hash of the deployed artifact; firmware reports the active model version in status messages.
12. **Simulation fallback.** Define how the simulator emits the same derived outputs (class + confidence) so dependent features can be built without the model; such results are `SIMULATED`.
13. **Write the model card** using [templates/model-card.md](templates/model-card.md) at `docs/hardware/models/<model>.md`.

## Engineering checklist

- [ ] ML-vs-DSP decision recorded with baseline result.
- [ ] Requirements include an `unknown` class, latency, memory, power and thresholds.
- [ ] FP/FN cost table drives chosen thresholds.
- [ ] Consent and retention documented; no raw audio/video leaves the device in production.
- [ ] Split by session/room; split manifest recorded.
- [ ] Quantized model evaluated on target; confusion matrix and latency recorded with evidence class.
- [ ] Threshold + hysteresis implemented; low confidence maps to `unknown`.
- [ ] Payload carries class, confidence, timestamp, model version — nothing raw.
- [ ] Model card complete; every metric links to its evaluation log.

## Common mistakes

- Random window split → near-duplicate windows in train and test inflate accuracy; split by session.
- Reporting desktop float accuracy as device accuracy → evaluate the quantized model on target.
- Claiming "95% accurate" with no stored evaluation → no metric without a recorded run; otherwise state `NOT_RUN`.
- Forcing every window into a known class → add `unknown` and a threshold.
- Flapping output (occupied/free every second) → smoothing plus hysteresis and dwell time.
- Streaming audio "just for debugging" to the backend → debug locally over the collection tool under consent.
- Using ML where a threshold on radar presence suffices → keep the DSP baseline.

## Output contract

- `docs/hardware/models/<model>.md` per [templates/model-card.md](templates/model-card.md): requirements, data, split manifest, metrics with evidence class, thresholds, version/hash, limitations.
- Decision record (ADR via `architect`, [adr.md](../../../docs/templates/adr.md)) when ML is chosen over DSP or a privacy-relevant data source is introduced.
- Firmware integration and simulator output changes within the allow-list.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md); unmeasured metrics are `NOT_RUN`.

## Verification

- Reviewer recomputes one metric from the stored confusion matrix and checks the split manifest has no shared sessions.
- On-target log shows model version/hash matching the model card.
- Network capture or broker subscription during a test run shows only derived payloads.

## References

- https://developer.imagimob.com/ (DEEPCRAFT Studio)
- https://documentation.infineon.com/psocedge/
- https://github.com/Infineon (PSOC Edge ML code examples, `mtb-example-*`)
- [templates/model-card.md](templates/model-card.md)
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes
- [technology-baseline.md](../../../docs/engineering/technology-baseline.md)
