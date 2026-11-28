# aau-ai-hackathon

**SpacePulse**: an intelligent space management platform for the Infineon hackathon.

This repository is organized as a multi-agent software engineering organization for GitHub Copilot (Copilot harness):

- Agents: [.github/agents/](.github/agents/). The entry point is **orchestrator**.
- Skills (workflows and procedures): [.github/skills/](.github/skills/)
- Repository rules: [.github/copilot-instructions.md](.github/copilot-instructions.md) and [.github/instructions/](.github/instructions/)
- Governance, templates and delivery state: [docs/](docs/README.md)

Start with the [invocation guide](docs/agents/invocation-guide.md).

## Booking timers and ghost-booking release

### Configured settings

Defaults live in [appsettings.json](src/backend/SpacePulse.Host/appsettings.json) and the option classes; override any
of them with an environment variable such as `SpacePulse__Timers__GracePeriodSeconds`. Out-of-range values stop the
backend at startup.

| Setting | App default | Compose stack | Allowed range | Meaning |
|---|---|---|---|---|
| `SpacePulse:Timers:CheckInLeadSeconds` | 600 (10 min) | 600 | 1–3600 | Check-in opens this long before the booking starts |
| `SpacePulse:Timers:GracePeriodSeconds` | 600 (10 min) | **60** (`SPACEPULSE_GRACE_PERIOD_SECONDS`) | 30–3600 | Check-in stays open this long after the start |
| `SpacePulse:Timers:StaleThresholdSeconds` | 30 | 30 | 15–120 | A room with no sensor telemetry for this long becomes `Unknown` |
| `SpacePulse:Bookings:GhostSweepIntervalSeconds` | 5 | 5 | 1–15 | How often the ghost evaluator runs |
| `SpacePulse:Bookings:GhostSettleSeconds` | 5 | 5 | 0–10 | Wait after grace expiry and minimum continuous MQTT listening before deciding |
| `SpacePulse:Occupancy:StaleSweepIntervalSeconds` | 1 | 1 | 1–5 | How often stale rooms are pushed as `Unknown` |
| `SpacePulse:Bookings:BookableFrom` / `BookableTo` | 07:00 / 22:00 | same | 15-min boundaries | Bookable local hours (15-minute slots) |
| `SpacePulse:Organization:TimeZone` | `Europe/Vienna` | same | IANA id | Local time zone |

The noise class becomes `Unknown` 60 s after the last noise value. This is a fixed rule, not a setting. The control
panel cannot change any of these timers.

### Check-in window

Each booking stores its check-in window when it is created, so later timer changes don't move it:

- opens = `max(start − CheckInLead, createdAt)`
- closes (grace expiry) = `max(start, createdAt) + GracePeriod`

With the app defaults, a 10:00 booking can be checked in between 09:50 and 10:10. In the compose stack the window is
09:50 to 10:01. A booking is checked in (`CheckedIn`) when either:

- the booker presses **Check in** while the window is open (manual), or
- the room sensor reports `Occupied` at any time while the window is open (presence; no action needed). This includes
  the demo camera: when the room's input source is set to **Camera**, a person seen for at least 2 s is published as
  `Occupied` and checks the booking in automatically. If the bridge sends nothing for 10 s, the room becomes `Unknown`, which never checks in.

### When is a booking a ghost booking?

A booking that is still unchecked (`Confirmed`) when the window closes is evaluated about 5–10 s later (settle +
sweep interval). The evaluator releases a booking only when absence is **verified**, so it fails safe:

1. If an `Occupied` reading arrived inside the window, the booking is checked in, not released.
2. The booking is **auto-released** (`AutoReleased`, room freed) only if **all** of these are true: the room has a
   sensor; it was never `Occupied` during the window; the state at grace expiry is `Vacant`; at least 80 % of the window
   had a known (non-`Unknown`) state; and there were no data-quality problems (clock skew, late or out-of-order
   messages, device reboot).
3. Otherwise the booking is **kept** and marked *Unconfirmed* (for example: no sensor, room `Unknown`/offline, too little
   data).

No decision is made while the backend's MQTT ingestion is down or has been listening for less than `GhostSettleSeconds`.

### Leaving the room during a meeting (e.g. to get a coffee)

This **does not release the booking**. Once the booking is `CheckedIn` (by presence or manually), the ghost evaluator
never looks at it again. The booking stays active until its end time, however long the room is empty afterwards.
Ghost release only applies to bookings where nobody was detected in the room for the whole check-in window. Note:

- Presence only counts **inside** the check-in window. If you are in the room more than `CheckInLead` before the start
  and leave before the window opens, that visit doesn't count.
- In the compose demo stack the grace period is only 60 s, so arrive (or press **Check in**) within a minute of the start
  time, or raise `SPACEPULSE_GRACE_PERIOD_SECONDS`.

Validate configuration changes with:

```
node scripts/validate-agent-ecosystem.mjs
```
