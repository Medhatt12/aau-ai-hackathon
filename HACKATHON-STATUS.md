# SpacePulse — Hackathon Status (for presentation and video)

_Last updated: 28 Nov 2026, ITER-03 (demo quick start switched to the room-signal control panel, FEAT-014)._

## The idea in one sentence
**Every booked room is a used room.** SpacePulse lets people book meeting rooms, uses privacy-friendly sensors to see if a booked room is really used, and frees "ghost-booked" rooms automatically, so colleagues can use them and empty rooms can save energy.

## The problem
- People book rooms "just in case" and never show up. Others can't find a free room.
- Facility managers can't see real room usage without cameras.
- Empty rooms are still heated, cooled and lit.

## What works today (you can demo this)
| Area | What a user can do | Status |
|---|---|---|
| Start-up | The whole system starts with one command. | Working |
| Sign-in | Demo users sign in: **Emma** and **Ben** (employees), **Felix** (facility manager). Each role sees what it is allowed to. | Working |
| Simulated sensors | 6 simulated room sensors send live data over MQTT. Felix sees them online on the Devices page, labelled **SIMULATED**. | Working |
| Find a room | Pick date, time and number of people → see which rooms are free. | **New in ITER-01** |
| Book a room | Book in 2 clicks after searching. Rules are enforced: 15-minute steps, 15 min–4 h, up to 14 days ahead, 07:00–22:00, room capacity, max 5 upcoming bookings. | **New in ITER-01** |
| No double bookings | If two people book the same room and time — even 10 at the same moment — exactly one wins; the others see "Room already booked". | **New in ITER-01** |
| Room schedule | See when a room is booked. Other people's bookings show only the time, not the name or title (privacy). | **New in ITER-01** |
| My bookings | See upcoming and past bookings and cancel one before it starts. | **New in ITER-01** |
| Facility manager | Felix can cancel anyone's booking, but must give a reason (recorded). | **New in ITER-01** |
| Security | Login protection, role checks, CSRF protection, rate limits, strict browser security policy (CSP), hardened containers. | Working |
| Sensor control panel | Operator drives each simulated room sensor (occupied / vacant / unknown, noise, online / offline) from a local control panel, labelled **SIMULATED**; optional demo camera stand-in. | **ITER-03, in verification** |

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
- **Privacy by design:** devices send only results (present / not present, noise level). No cameras, no audio, no personal tracking. (The optional demo camera bridge is a SIMULATED stand-in that runs only on the presenter's laptop when started by hand; images never leave memory — BR-030a, not a product feature.)
- **Runs locally** in containers (Podman) with one start command.

## Quality in numbers (ITER-01)
- Automated tests: backend **389**, frontend **172**, simulator **67** (unchanged since ITER-00), browser end-to-end **22/22**, API checks **23/23** — all passing.
- Each change was checked by an independent code review, a security review and a UX review before acceptance.
- Concurrency test: 10 people book the same slot at once → exactly 1 succeeds, 9 are rejected, 20 rounds in a row.

## Ideas for the video (≈ 2½ minutes, control-panel flow — all sensor signals are SIMULATED)
1. **Hook (15 s):** "Ever searched for a room while booked rooms sit empty?" Show an empty booked room.
2. **Booking (20 s):** Emma signs in and books **Orion starting now** in two clicks.
3. **The sensor panel (15 s):** Show the control panel — big **SIMULATED** label, one card per room. Explain: "This stands in for the Infineon sensor; it only sends *present / not present* and a noise level."
4. **Ghost booking released (30 s):** Leave Orion on **Vacant**. After the grace period (60 s demo setting; 10 min in real use) the booking is released automatically and the live board shows Orion free again.
5. **Room in use is kept (20 s):** Emma books Orion again, then set Orion to **Occupied** in the panel → the booking is kept (checked in by presence).
6. **Fail-safe (20 s):** Set a booked room's device to **Offline (graceful)** → the board shows **Unknown** and the booking is kept as *Unconfirmed* — no sensor, no automatic release.
7. **Noise (10 s):** Move the noise slider → the board's relative noise level changes.
8. **Camera (optional, 20 s):** Switch one room to **Camera**: a person in front of the laptop makes the room Occupied. Say the privacy notice (BR-030a): demo-only stand-in, SIMULATED, images never stored or sent, only "occupied + confidence" leaves the tool, bystanders informed.
9. **Vision (15 s):** Empty rooms switch to Eco and save energy; fair rewards for people who release rooms.

