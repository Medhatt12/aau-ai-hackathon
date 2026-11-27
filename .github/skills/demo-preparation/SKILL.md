---
name: demo-preparation
description: Prepares a reproducible end-to-end demo of the current ACCEPTED increment - demo script with steps, expected observable outcomes and business-value talking points, deterministic seed data, simulator scenario files, reset procedure, pre-flight checklist, honest fallback plan (simulator announced as simulated if hardware fails), timing rehearsal and recording backup. Use when an iteration review, stakeholder or hackathon demo is planned, when a demo must be rehearsed or reset, or when deciding what may be shown as working.
argument-hint: <ITER-##>
---

# Demo Preparation

## Purpose

Make every demo repeatable, honest and tied to business value: anyone on the team can reset the system and walk the same script with the same observable results. Only `ACCEPTED` functionality is presented as working; simulated evidence is always announced as simulated.

## When to use

- An iteration review or external demo is scheduled (`orchestrator` coordinates; `integration-engineer` owns the stack; `product-owner` owns narrative and talking points; `qa-engineer` rehearses; `iot-engineer`/`embedded-engineer` for device parts; `python-developer` for simulator scenarios).
- The demo script needs updating after a new increment is `ACCEPTED`.
- Do not use for: release readiness judgement (`release-validation` — must be `PASS` first), marketing material.

## Prerequisites

- Latest `INT-<ITER>` report with verdict `PASS` and the list of `ACCEPTED` features in `docs/delivery/CURRENT_STATE.md`.
- Working `podman compose` stack (`container-deployment`), simulator with scenario support, seed mechanism.
- Hardware status known: available (`HW-PHYSICAL`/`HW-REMOTE`) or not.
- If the increment is not `ACCEPTED`, either exclude it or label it explicitly "work in progress — not accepted".

## Procedure

1. **Select the storyline:** 1–3 user journeys from `ACCEPTED` features that show business value (e.g. SpacePulse: book a room → occupancy appears live from the sensor → no-show detected as ghost booking → room released → energy/gamification effect on the dashboard).
2. **Write the script** from [templates/demo-script.md](templates/demo-script.md): per step — actor/persona, action, expected observable outcome, AC ID, talking point (business value), evidence class, fallback.
3. **Seed deterministic data:** versioned seed (fixed IDs, names, timestamps relative to a fixed demo clock if supported); one command to load it.
4. **Create simulator scenario files** for every real-time step with fixed seeds and timings (e.g. `scenarios/demo-ghost-booking.yaml`); verify each produces the same outcome on every run.
5. **Write the reset procedure:** single sequence (e.g. `podman compose down -v` → `up -d` → poll health → seed → verify) that returns the system to step 0 in a known time.
6. **Pre-flight checklist:** clean SHA matching the `INT` report, all services healthy, seed loaded, browser zoom/profile clean, notifications off, network/broker reachable, device powered and publishing (or fallback decided), screen resolution tested, recording running.
7. **Fallback plan:** for each risky step define a fallback — hardware → simulator scenario (presenter says "this is now simulated data"); live network → local stack; live demo → recorded backup video. Never present simulator output as hardware.
8. **Rehearse with timing:** full run at least twice from reset; record actual duration per step; cut steps to fit the slot with margin.
9. **Record a backup** of a successful rehearsal (screen recording) and store its path.
10. **Write the demo report** `DEMO-ITER-##` with script link, rehearsal results, known limitations and evidence classes.

### Honesty rules for presenters

- Say which parts are `ACCEPTED`, which are work in progress, and which use simulated data — before showing them.
- Do not pre-stage UI state that the script claims is produced live.
- If a step fails live, switch to its fallback and say so; do not retry silently more than once.
- Numbers shown (energy savings, occupancy rates) come from the seeded/simulated dataset; state that they are illustrative unless measured.

## Engineering checklist

- [ ] Every demo step maps to an `ACCEPTED` AC (or is labelled not accepted).
- [ ] Seed data and simulator scenarios are versioned and deterministic.
- [ ] Reset procedure verified to restore step 0.
- [ ] Each step has an expected observable outcome and a fallback.
- [ ] Evidence class stated for every device-related step.
- [ ] At least two timed rehearsals from reset completed.
- [ ] Backup recording exists and plays.

## Common mistakes

- Demoing from a dev branch with unreviewed changes → demo the SHA validated in `INT-<ITER>`.
- Manual data entry before the demo → scripted seed.
- Random simulator values producing a different story each run → fixed seeds and scripted timings.
- Silent switch to the simulator when the board fails → announce it as simulated.
- Talking points about features instead of value → tie each step to a user/business outcome.
- No reset between rehearsal and demo → stale state breaks the first step.

## Output contract

- `docs/delivery/reports/DEMO-ITER-##.md` (filed by `orchestrator`), based on [templates/demo-script.md](templates/demo-script.md), including: SHA, script, seed command, scenario files, reset procedure, pre-flight checklist results, rehearsal timings, fallback plan, recording path, known limitations, evidence classes.
- Seed scripts and scenario files committed in the repository's seed/simulator folders.

## Verification

- A team member not involved in preparation executes reset + script and observes every expected outcome.
- Rehearsal timings fit the slot with margin.
- Every hardware claim in the script is backed by `HW-PHYSICAL`/`HW-REMOTE` evidence; otherwise labelled `SIMULATED`.

## References

- [templates/demo-script.md](templates/demo-script.md)
- [delivery-report.md](../../../docs/templates/delivery-report.md)
- [iteration-plan.md](../../../docs/templates/iteration-plan.md)
- [quality-gates.md](../../../docs/engineering/quality-gates.md) — Gate G
- [delivery-modes.md](../../../docs/engineering/delivery-modes.md) — hackathon profile
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md) — evidence classes
- https://docs.podman.io/en/latest/markdown/podman-compose.1.html
