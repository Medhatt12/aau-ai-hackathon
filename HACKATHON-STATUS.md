# SpacePulse — Hackathon Status (for presentation and video)

_Last updated: 28 Nov 2026, end of iteration ITER-01._

## The idea in one sentence
**Every booked room is a used room.** SpacePulse lets people book meeting rooms, uses privacy-friendly sensors to see if a booked room is really used, and frees "ghost-booked" rooms automatically, so colleagues can use them and empty rooms can save energy.

## The problem
- People book rooms "just in case" and never show up. Others can't find a free room.
- Facility managers can't see real room usage without cameras.
- Empty rooms are still heated, cooled and lit.

## What works today (you can demo this)
| Area | What a user can do | Status |
|---|---|---|
| Start-up | The whole system starts with one command (`pwsh deploy/scripts/start.ps1`). | Working |
| Sign-in | Demo users sign in: **Emma** and **Ben** (employees), **Felix** (facility manager). Each role sees what it is allowed to. | Working |
| Simulated sensors | 6 simulated room sensors send live data over MQTT. Felix sees them online on the Devices page, labelled **SIMULATED**. | Working |
| Find a room | Pick date, time and number of people → see which rooms are free. | **New in ITER-01** |
| Book a room | Book in 2 clicks after searching. Rules are enforced: 15-minute steps, 15 min–4 h, up to 14 days ahead, 07:00–22:00, room capacity, max 5 upcoming bookings. | **New in ITER-01** |
| No double bookings | If two people book the same room and time — even 10 at the same moment — exactly one wins; the others see "Room already booked". | **New in ITER-01** |
| Room schedule | See when a room is booked. Other people's bookings show only the time, not the name or title (privacy). | **New in ITER-01** |
| My bookings | See upcoming and past bookings and cancel one before it starts. | **New in ITER-01** |
| Facility manager | Felix can cancel anyone's booking, but must give a reason (recorded). | **New in ITER-01** |
| Security | Login protection, role checks, CSRF protection, rate limits, strict browser security policy (CSP), hardened containers. | Working |

## What we plan to finish by the end of the hackathon
| Next step | What it shows | Status |
|---|---|---|
| **ITER-02 — Smart occupancy** (committed) | The sensor sees nobody in a booked room → the booking is released automatically and the room shows as free on a **live room board**. Users can check in and release a room early. | Next |
| **Hardening & demo** (committed) | A rehearsed, repeatable demo script with reset steps. | Planned |
| **ITER-03 — Responsible & efficient use** (stretch) | EcoPoints rewards for reliable users, fair penalties for no-shows (with appeal), empty rooms switch to **Eco** mode, estimated energy savings. | Only if time allows |
| Real Infineon hardware (stretch) | The team has **no PSoC Edge E84 boards**. If a remote Infineon Live Lab session is available, we show the board's radar presence demo, labelled **HW-REMOTE**. Otherwise the demo is fully **SIMULATED** and says so. | Best effort |

**Honesty rule for the demo:** anything simulated is always labelled SIMULATED. We never claim real hardware results we don't have.

## Architecture (simple overview)
```mermaid
flowchart LR
  U[Browser<br/>Angular web app] -->|HTTPS / REST| N[nginx<br/>web server + proxy]
  N -->|/api| B[Backend<br/>ASP.NET Core .NET 10]
  B --> D[(SQLite database)]
  S[Device simulator<br/>Python, 6 rooms] -->|MQTT telemetry| M[MQTT broker<br/>Mosquitto]
  E[PSoC Edge E84<br/>future / remote only] -.->|same MQTT contract| M
  M -->|MQTT| B
```
- **Frontend:** Angular web app (works on phone and desktop, accessible). Served by nginx.
- **Backend:** one .NET service split into clear modules: **Identity** (sign-in, roles), **Rooms**, **Bookings** (new), **Device Integration** (MQTT ingestion).
- **Database:** SQLite. Double bookings are blocked by the database itself (each 15-minute slot of a room can be claimed only once).
- **Devices:** sensors talk MQTT through the Mosquitto broker, and each device has its own login and permissions. The **simulator** uses exactly the same messages a real Infineon board would use, so a real board can replace a simulated one later.
- **Privacy by design:** devices send only results (present / not present, noise level). No cameras, no audio, no personal tracking.
- **Runs locally** in containers (Podman) with one start command.

## Quality in numbers (ITER-01)
- Automated tests: backend **389**, frontend **172**, simulator **67** (unchanged since ITER-00), browser end-to-end **22/22**, API checks **23/23** — all passing.
- Each change was checked by an independent code review, a security review and a UX review before acceptance.
- Concurrency test: 10 people book the same slot at once → exactly 1 succeeds, 9 are rejected, 20 rounds in a row.

## Ideas for the video (≈ 2 minutes)
1. **Hook (15 s):** "Ever searched for a room while booked rooms sit empty?" Show an empty booked room.
2. **Booking (30 s):** Emma finds a room for 4 people and books Vega in two clicks.
3. **Fairness (20 s):** Ben tries the same slot → "Room already booked". Mention: even 10 people at once, exactly one wins.
4. **Privacy (15 s):** Ben sees only "Booked 10:00–11:00", not who booked or why.
5. **Sensors (20 s):** Felix opens Devices → simulated sensors online, clearly labelled SIMULATED. Explain the Infineon PSoC Edge E84 does the sensing on the device, with no cameras.
6. **Vision (20 s):** Next step: no-show detected → room released automatically → live board turns green → energy saved.

## Demo quick start
1. `pwsh deploy/scripts/start.ps1` (wait for "SpacePulse is up").
2. Open http://localhost:8080 and sign in as Emma (password from your local `.env`).
3. Rooms → search → **Book** → My bookings → **Cancel**.
4. Sign in as Ben in a second browser and try the same slot to show the conflict.
5. Sign in as Felix → Devices (simulated sensors), and a room schedule → cancel with a reason.
