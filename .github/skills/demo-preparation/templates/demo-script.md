# DEMO-ITER-## — <increment title>

| Field | Value |
|---|---|
| Iteration | `ITER-##` |
| Candidate SHA | `<commit>` (must match `INT-ITER-##`) |
| Integration report | `INT-ITER-##` — verdict `PASS` |
| Features shown | `FEAT-###` (ACCEPTED), ... |
| Presenter / operator | `<name>` / `<name>` |
| Slot length / rehearsed length | `<mm:ss>` / `<mm:ss>` |
| Hardware status | available `HW-PHYSICAL` / `HW-REMOTE` / not available |

## 1. Storyline

One paragraph: who the user is, the problem, and the value shown.

## 2. Setup and reset

```text
# reset to step 0 (example; replace with repository commands)
podman compose down -v
podman compose --profile simulator up --build -d   # then poll until all services are healthy
<seed command>
<verification command, e.g. health check>
```

Seed data version: `<file/path>` · Simulator scenarios: `<paths>`

## 3. Pre-flight checklist

- [ ] Checked-out SHA equals candidate SHA
- [ ] All services `healthy` (`podman compose ps`)
- [ ] Seed loaded and verified
- [ ] Device publishing (or fallback to simulator decided and will be announced)
- [ ] Browser profile clean, zoom and resolution tested, notifications off
- [ ] Backup recording available at `<path>`
- [ ] Screen recording started

## 4. Script

| # | Persona / action | Expected observable outcome | AC ID | Talking point (business value) | Evidence class | Fallback |
|---|---|---|---|---|---|---|
| 1 | | | `US-###-AC#` | | `SIMULATED` / `HW-PHYSICAL` / `HW-REMOTE` / n/a | |
| 2 | | | | | | |

## 5. Fallback plan

| Risk | Detection | Fallback | What the presenter says |
|---|---|---|---|
| Hardware not publishing | No update within `<n>` s | Run scenario `<file>` | "We are now showing simulated sensor data." |
| Stack failure | Health check fails | Play backup recording | "This is a recording of today's rehearsal." |

## 6. Rehearsal log

| Run | Date/time | Duration | Issues | Result |
|---|---|---|---|---|
| 1 | | | | `PASSED` / `FAILED` |
| 2 | | | | |

## 7. Known limitations

- Not-accepted or simulated-only capabilities, deferred findings, `NOT_RUN` checks.
