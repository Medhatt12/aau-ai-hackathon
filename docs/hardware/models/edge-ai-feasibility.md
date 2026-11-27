# Edge AI Feasibility — SpacePulse on PSoC Edge E84 (INIT-T05)

Status: DRAFT (offline analysis, 2026-11-27). Owner: `edge-ai-engineer`. **No model has been trained, run or evaluated; every metric is `NOT_RUN`.**
Inputs: [backlog](../../product/backlog.md), [business rules](../../product/business-rules.md) (BR-012, BR-016, BR-017 v2, BR-018, BR-024, BR-027, BR-028, BR-030), [mqtt-telemetry-v1](../../architecture/contracts/mqtt-telemetry-v1.md).

## 1. Verification status of platform claims

All of the following are **UNVERIFIED**. Nothing in this repo confirms them, and no network lookups were done for this analysis.

| Claim | Status | Confirm at |
|---|---|---|
| E84 has Cortex-M55 + Ethos-U55 NPU (+ M33) | UNVERIFIED | https://www.infineon.com/ (PSoC Edge E84 product page / datasheet) |
| E84 eval kit has a 60 GHz radar (XENSIV BGT60xx) and a PDM MEMS microphone | UNVERIFIED (INIT-T04 capability spike) | https://www.infineon.com/ (kit user guide) |
| Vendor presence-detection library/example for the radar exists for E84 | UNVERIFIED | https://github.com/Infineon (ModusToolbox code examples, e.g. "radar presence") |
| DEEPCRAFT Studio (ex-Imagimob) ready models / starter projects (e.g. presence, audio events) deployable to E84 | UNVERIFIED | https://developer.imagimob.com/ |
| Mic sensitivity/calibration data allowing absolute dB(A) | UNVERIFIED | Kit user guide + mic datasheet (https://www.infineon.com/) |

## 2. Summary decision

| # | Use case | Decision | Approach | Release | Dev-hours (est.) | Risk |
|---|---|---|---|---|---|---|
| 1 | Presence / occupancy | **DSP / vendor algorithm, no custom ML** | Vendor radar presence algorithm (macro + micro motion) + debounce/hysteresis on device | **MVP** (US-015, conditional on hardware) | 8–10 (within US-015 10 h) | Medium |
| 2 | Noise level (Quiet Zones) | **Deterministic DSP, no ML** | PDM → A-weighting → Leq over 10 s window → dB | **Stretch** (US-026, COULD) | 5–6 (US-026 6 h) | Low–Medium |
| 3 | Forgotten-item detection | **Out (on-device). Simulation only** | Radar static-scene change after room empties = research spike; camera **rejected** (BR-030) | **Out** for on-device (US-029 WONT); US-027 stays SIMULATED | spike 12–20; not planned | High |

Rationale: binary room-level presence and sound level are solved by signal processing; custom ML adds data-collection, consent and evaluation cost with no demonstrated benefit within a hackathon budget. ML is justified only if the DSP baseline fails its AC on target.

## 3. Use case 1 — Presence / occupancy (US-015, FEAT-005)

| Item | Specification |
|---|---|
| Decision | Use vendor radar presence algorithm (UNVERIFIED availability); if absent, simple DSP: range-FFT energy + micro-Doppler/phase variance per range bin vs adaptive empty-room baseline. Custom ML (DEEPCRAFT) only as fallback if the DSP baseline fails US-015-AC1/AC2. |
| Candidate source | Infineon ModusToolbox radar presence example (https://github.com/Infineon) or DEEPCRAFT presence starter (https://developer.imagimob.com/) — both UNVERIFIED |
| Output → contract | `occupancy.state` (`occupied`/`vacant`/`unknown`), `occupancy.confidence` (0–1). **Do not send `occupancy.peopleBand`** (BR-017 v2). Model/algorithm version via `softwareVersion` (contract has no `model` field — see Q1). `source:"physical"`. |
| `unknown` | During warm-up/baseline calibration (after boot) and on sensor fault/frame timeouts. Never mapped to vacant (BR-016). |
| Threshold + hysteresis (initial, to tune) | Enter `occupied`: presence score ≥ 0.6 for ≥ 1 s (meets 3 s p95, AC1). Exit to `vacant`: score < 0.4 continuously for vacancy timeout **30 s** (≤ 60 s, AC2; tune in spike). Micro-motion (breathing) must hold `occupied` for a still, seated person. |
| Confidence | Algorithm-native score if exposed, else normalized margin to threshold, smoothed (EMA). Labelled as a heuristic score, not a calibrated probability, until evaluated. |
| Error cost | **False vacant is costlier** (wrongly verified ghost booking → auto-release/penalty, Eco while in use). Bias towards `occupied`; BR-012 already requires ≥ 80 % known and never-occupied. False occupied only costs a missed release/energy. |
| Latency / memory budget | Decision ≤ 1 s after frame; end-to-end to UI ≤ 3 s p95. RAM ≤ 64 KB, flash ≤ 128 KB (budget, NOT_RUN). Runs on M55/M33 CPU; NPU not needed. |
| Data collection (privacy) | Only derived radar features/scores logged locally on the dev PC for tuning; **no camera ground truth**; ground truth via manual tap log (enter/leave timestamps) by consenting team members. Consent recorded in team log; data deleted after hackathon. |
| Evaluation plan | ≥ 20 enter/leave trials (AC1), split by **session and room** (tune in room A, test in room B/other day). Scenarios: empty, 1 person still seated, 1 typing, 2+ people, person outside door/through wall, fan/AC running. Report confusion matrix, enter latency p95, false-vacant rate during still-seated sessions. |
| Fallback | Simulator publishes same contract with `source:"simulated"`, `deviceId` `sim-*`, badge `SIMULATED` (BR-018, DEC-002). |
| Risk | Medium: still occupants missed; through-wall detection; vendor example availability. |

## 4. Use case 2 — Noise level for Quiet Zones (US-025/US-026, FEAT-010)

| Item | Specification |
|---|---|
| Decision | Deterministic DSP. Acoustic classification (speech/typing/etc.) **rejected**: not needed by BR-028 (level classes only), adds privacy surface and evaluation burden. |
| Pipeline | PDM mic → PCM 16 kHz in RAM ring buffer → DC removal → A-weighting IIR (biquads) → mean-square → Leq over `windowSec` = 10 s → dB(A) = 10·log10(ms) + calibration offset. Samples are overwritten in RAM, never stored or transmitted. |
| Candidate source | PDM/PCM driver from ModusToolbox examples (https://github.com/Infineon) — UNVERIFIED; A-weighting is standard DSP (own implementation, no ML). |
| Output → contract | `sound.levelDbA` (20–130, clamp), `sound.windowSec` = 10, `sound.calibrated` = `false` unless calibrated against a reference meter → UI "relative level" (US-026-AC2). No `confidence` field for sound in contract. |
| Threshold + hysteresis | Classes per BR-028 computed on **backend** (Quiet < 45, Moderate 45–60, Loud > 60 dB(A); Quiet Zone = 5-min median Quiet). The 5-min median is the hysteresis; no extra device threshold. Unknown after 60 s (backend). |
| Calibration | Optional: compare against a phone/SLM reference at 3 levels (~40/55/70 dB(A)); store single offset. Without it, values are relative only. |
| Latency / memory | 1 publish / 10 s; RAM ≤ 16 KB (buffers), CPU load low (budget, NOT_RUN). |
| Data collection (privacy) | **No audio recorded at all**, including during development; only computed levels logged. Same-room conversations are not captured beyond 10 s energy values. |
| Evaluation plan | Broker capture 5 min → only level values (US-026-AC1). Accuracy vs reference meter at 3 levels, 2 rooms (NOT_RUN). |
| Fallback | Simulated levels (US-025), `SIMULATED` badge. |
| Risk | Low–Medium: mic access/driver availability, uncalibrated values misread as absolute (mitigated by label). |

## 5. Use case 3 — Potential forgotten-item detection (US-027/US-029, FEAT-011)

| Option | Assessment |
|---|---|
| On-device camera + object detector (NPU) | **Rejected.** BR-030 forbids cameras in this product. Even with on-device inference and no image transmission, a camera in a meeting room is a privacy and trust risk (capture of people, screens, documents). Would require DPIA, signage, consent — out of scope. |
| Radar static-scene change after room becomes vacant | Research spike only. Idea: store empty-room radar range-profile baseline at session start (vacant), compare profile after vacancy confirmed (e.g. ≥ 2 min vacant); persistent new static reflector → `potentialItemLeft`. Likely issues: small/soft items (phones on table, scarves) weak reflectors, moved chairs → false positives, multipath. Feasibility **unknown**; no vendor model known (UNVERIFIED). |
| Decision | **Out for this release** (US-029 WONT confirmed). US-027 runs on **simulated** detections only. |
| Output → contract | `item.potentialItemLeft` (bool), `item.confidence` (0–1). Backend applies BR-027 threshold 0.7. Simulated: `source:"simulated"`. |
| Threshold (if ever built) | Device emits only after room `vacant` ≥ 2 min and change persists across ≥ 3 consecutive checks over 60 s; backend notifies at ≥ 0.7. False positives (chair moved) cost user trust → prefer high threshold. |
| Data / evaluation (future) | Staged items (phone, laptop, bag, bottle, keys) × positions × rooms, no people present during capture, radar features only; split by room/day; report per-item recall and FP per empty-room hour. |
| Effort / risk | 12 h story + 8–20 h research; **High** risk. |

## 6. Simulated fallbacks (all use cases)

| Use case | Simulator behaviour | Label |
|---|---|---|
| Occupancy | Scripted scenarios (enter, still person, leave, unplug → `unknown`/silence) with confidence 0.8–0.95 | `SIMULATED`, `deviceId` `sim-*` |
| Noise | Scripted level traces (quiet 35–42, moderate 50, loud 65 dB(A)), `calibrated:false` | `SIMULATED` |
| Item | Scripted detections (0.82 notify / 0.6 no notify, per US-027 AC) | `SIMULATED` |

Simulated outputs are never presented as model output or as physical evidence (BR-018).

## 7. Open questions

- Q1 (architect/iot): contract has no `model`/algorithm-version field; use `softwareVersion` or add optional `occupancy.algorithm` in v1.1?
- Q2 (architect): the valid physical example in mqtt-telemetry-v1 includes `peopleBand:"2-4"` for a physical device; BR-017 v2 forbids people count in MVP — remove from example/schema?
- Q3 (embedded/INIT-T04): confirm radar + mic on the kit and vendor presence example availability.
- Q4 (product-owner): accept 30 s vacancy timeout bias (fewer false vacant, slower Eco/release)?
