# Hardware Strategy — PSoC Edge E84 in SpacePulse

| Field | Value |
|---|---|
| Owner | embedded-engineer (INIT-T04) |
| Date | 2026-11-27 |
| Status | Proposed — revised for DEC-013 (no E84 kits; Infineon Live Lab only). All capabilities `UNVERIFIED` ([capabilities.md](capabilities.md)) |
| Principle | The simulator is the primary producer (DEC-002). Hardware is an **add-on**: one remote Live Lab board feeds a separate room "Live Lab (remote)" via registry assignment (ADR-0009); no backend change. |
| Evidence target | **`HW-REMOTE` only.** `HW-PHYSICAL` is **not achievable** this release (no kit in hand, DEC-013). |

## 1. Reality after DEC-013

| Fact | Consequence |
|---|---|
| Team has no E84 kit | No local build→flash→observe loop; no `HW-PHYSICAL` evidence; former S1–S5 physical plan withdrawn |
| Infineon Live Lab (TenXer Labs) offers a "PSOC™ Edge E84 Evaluation" lab with live video (orchestrator observation 2026-11-27) | Only remote path. Page does **not** state custom firmware upload, serial console, network egress, session length or booking → all `UNKNOWN` |
| Remote board sits in a vendor lab | It **cannot sense our demo room**. Its radar sees whatever is in front of it in the lab. It never represents room "Orion" or any real SpacePulse room; it feeds only room "Live Lab (remote)" (US-015 reframed) |
| Replay of recorded Live Lab output | `SIMULATED` (BR-018), never `HW-REMOTE` |

```
Level A:  Live Lab E84 runs vendor radar presence example → observed via video/log → capability evidence HW-REMOTE (no SpacePulse data flow)
Level B:  Live Lab E84 runs OUR firmware → mqtt:telemetry@v1 / status@v1 → internet-reachable broker → backend → room "Live Lab (remote)" badge HW-REMOTE
```

| Item | Scope | Not in scope |
|---|---|---|
| Boards | 1 Live Lab session board, `deviceId pse84-remote-01` (name to confirm with registry), room "Live Lab (remote)" | any board in our room, fleet |
| Sensing | radar presence → binary occupancy, as observable remotely | people count (BR-017 v2), IMU, camera, mic (no remote sound source we control) |
| Actuator | none planned (LED via video only if Level B achieved and time permits) | anything mains-powered |

## 2. First Live Lab session checklist (unknowns to resolve — 1 h timebox)

| # | Question | How to answer in session | Blocks |
|---|---|---|---|
| L1 | Can a slot be booked/started at all, and how long does a session last? Can we reconnect? | start lab; note timer/limits; screenshot | everything |
| L2 | Which kit exactly (ordering code, revision, attached radar/display)? | video + any lab info page; screenshot | capability log |
| L3 | Which preloaded demos/examples exist? Is a radar presence example among them? | lab UI; screenshot list | Level A |
| L4 | Is radar output observable (video of display, serial/web log)? Can someone/something move in front of the radar (operator, motorised target)? | run example; record what changes on enter/leave | Level A |
| L5 | Is serial log access provided (web terminal)? Can it be copied/exported? | lab UI | Level A evidence quality, Level B debug |
| L6 | Can a **custom binary** be uploaded and flashed? Which format (.hex/.elf), size limit, signing (PSoC Edge secure boot) requirements? | lab UI / help; try unmodified blinky built locally only if L6 = yes | Level B |
| L7 | Does the board have Wi-Fi/internet egress? To which hosts/ports (1883? 8883? only 443?) | lab docs/help; if custom FW allowed, run unmodified Wi-Fi example and observe log | Level B |
| L8 | Terms of use: may we connect it to our external broker and show it in a public demo? | lab T&C | Level B, demo |

Record answers in `docs/hardware/verification/live-lab-session-01.md` (to be created at the session) with screenshots; label `HW-REMOTE`.

## 3. Staged plan

| Stage | When | Work | Exit evidence |
|---|---|---|---|
| R0 Access | before ITER-01 ends | human books/starts a Live Lab session (DEC-013) | session screenshot with date/time |
| R1 Unknowns | first session | checklist §2 L1–L8 | session record |
| R2 Level A | first/second session | run vendor radar presence example; ≥ 10 enter/leave observations if a movable target exists | video/screenshots + log, `HW-REMOTE` |
| **Go/no-go** | **end of ITER-01** | §4 | decision recorded in backlog / mvp-scope |
| R3 Level B (only if GO-B) | ITER-02 | ModusToolbox install; build Wi-Fi MQTT example; upload; then integrate radar → contract payloads, `bootId`/`seq`, heartbeat, reconnect, watchdog | broker capture validating against `mqtt:telemetry@v1` / `mqtt:status@v1` |
| R4 Acceptance | ITER-02/03 | reframed US-015 AC, room "Live Lab (remote)" | QA evidence, `HW-REMOTE` |

## 4. Revised go/no-go (end of ITER-01)

| Level | GO criteria (all required) | Evidence class | Est. hours |
|---|---|---|---|
| **A** — vendor radar presence verified remotely | A1 session obtained (L1); A2 radar presence example runs on the Live Lab E84 (L3); A3 presence change observable via video or log on ≥ 8/10 enter/leave events, or documented as not testable if no movable target | `HW-REMOTE` capability evidence only — no SpacePulse data, no room badge beyond "capability shown" | **3–5 h** (1 h unknowns + 2 h radar observation + 1–2 h docs/evidence) |
| **B** — remote board publishes our `mqtt:telemetry@v1` | Level A GO **plus** B1 custom firmware upload works (L6); B2 network egress to an external host/port (L7); B3 internet-reachable broker exists and is approved by **security-engineer** (see below); B4 ModusToolbox installed and an example builds locally; B5 messages captured at broker validate against contract | `HW-REMOTE` for room "Live Lab (remote)" | **+14–18 h** (MTB install 2 h, upload/egress spike 4 h, MQTT+radar integration 6–8 h, acceptance 2–4 h); excludes broker exposure work (security/iot) |

- **Level B requires an internet-reachable broker.** This changes the security posture (current design: plain 1883 on isolated demo LAN). **Flagged for security-engineer** — not designed here.
- Level A only ⇒ US-015 shows a capability record (`HW-REMOTE`), the live demo data stays `SIMULATED`.
- **Fallback:** no slot, Level A NO-GO, or swap rule triggered ⇒ fully `SIMULATED` demo per backlog §"Hardware unavailable" (US-015 replaced by US-023+US-010+US-014+US-018), labelled.

## 4a. Former physical-board plan (withdrawn)

The G1–G4 physical criteria (board in hand, local flash, LAN broker, in-room radar trials) are **withdrawn** by DEC-013. They become valid again only if a kit is obtained; reinstate via a new decision.

## 5a. Simulation-only (this release)

| Feature | Reason |
|---|---|
| Forgotten-item detection (US-027; US-029 WONT) | BR-030 no cameras; model feasibility unknown (INIT-T05) |
| All real/demo rooms (incl. Orion) | remote board cannot sense our room (DEC-013) |
| Eco/Comfort LED (US-022), noise (US-026) | no kit; only revisit if Level B GO |
| Fault injection (duplicates, skew, malformed…) | simulator owns it; firmware only does reboot/disconnect naturally |
| Noise level unless US-026 is pulled in | COULD |

## 5b. Evidence labelling (BR-018)

| Situation | Label |
|---|---|
| Board in the room, our firmware, our broker | `HW-PHYSICAL` — **not achievable this release** (DEC-013) |
| Infineon Live Lab board observed/run live during a session | `HW-REMOTE` |
| Simulator, replay of recorded Live Lab output, desk analysis | `SIMULATED` / not evidence |
| Vendor documentation / Live Lab web page only | `UNVERIFIED` — never shown as a capability |

Evidence class is assigned by the device registry (ADR-0009): Live Lab boards are registered as `HW-REMOTE`; firmware payload `source` value for Level B to be agreed with iot-engineer/architect (contract owner). Current state: **no HW evidence of any class**.

## 6. Safety and privacy

- No actuation planned on the remote board; never mains/building/safety systems (BR-025).
- Only derived values leave the device: occupancy state. No radar frames, audio or images transmitted or stored by our firmware (BR-030, US-015-AC4). The Live Lab's own video feed is vendor-operated; do not record/redistribute it beyond evidence screenshots permitted by lab terms (L8).
- Level B credentials (broker user/password) must never be embedded in a binary uploaded to a third-party lab without security-engineer approval — open item for security-engineer.

## 7. Open questions for the human

| # | Question | Blocks |
|---|---|---|
| Q1 | Who books/starts the first Live Lab session, and when (must be before end of ITER-01)? Does it need an Infineon account? | Level A |
| Q2 | Is Level A (capability evidence only, demo data `SIMULATED`) an acceptable outcome, or is Level B required to keep US-015? | scope |
| Q3 | If Level B: accept the security change of an internet-reachable broker (decision with security-engineer), and who installs ModusToolbox on which PC (admin rights)? | Level B |
| Q4 | May Live Lab screenshots/video be shown in the public demo? | evidence, demo |
