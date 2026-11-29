# SpacePulse — Hackathon Status (for presentation and video)

_Last updated: 29 Nov 2026, after ITER-04 (Eco/Comfort mode + sustainability dashboard). ITER-00 … ITER-04 are done._

## The idea in one sentence
**Every booked room is a used room.** SpacePulse lets people book meeting rooms, uses privacy-friendly sensors to see if a booked room is really used, and frees "ghost-booked" rooms automatically, so colleagues can use them and empty rooms can save energy.

## The problem
- People book rooms "just in case" and never show up. Others can't find a free room.
- Facility managers can't see real room usage without cameras.
- Empty rooms are still heated, cooled and lit.

## What works today (you can demo this)
| Area | What a user can do | Since |
|---|---|---|
| Start-up | The whole system (web app, backend, database, MQTT broker, simulator) starts with one command. | ITER-00 |
| Sign-in | Demo users sign in: **Emma** and **Ben** (employees), **Felix** (facility manager). Each role sees what it is allowed to. | ITER-00 |
| Simulated sensors | 6 simulated room sensors (one per room; Atlas has no sensor) send live data over MQTT. Felix sees them on the Devices page, labelled **SIMULATED**. | ITER-00 |
| Find & book a room | Pick date, time and number of people → see free rooms → book in 2 clicks. Rules: 15-minute steps, 15 min–4 h, up to 14 days ahead, 07:00–22:00, room capacity, max 5 upcoming bookings. | ITER-01 |
| No double bookings | Even 10 people booking the same slot at the same moment → exactly one wins, the others see "Room already booked". | ITER-01 |
| Room schedule & privacy | Other people's bookings show only the time, not the name or title. | ITER-01 |
| My bookings | See upcoming and past bookings, cancel before start. Felix can cancel anyone's booking with a recorded reason. | ITER-01 |
| Check-in | A booking is checked in automatically when the sensor sees presence, or manually with **Check in**. | ITER-02 |
| Ghost booking auto-release | Nobody shows up during the check-in window → the booking is **released automatically** and the room becomes free (grace period: 10 min normally, 60 s in the demo). | ITER-02 |
| Fail-safe | No sensor data / device offline → room shows **Unknown** and the booking is kept as *Unconfirmed*. Never released without verified absence. | ITER-02 |
| Release early | Finished early? Release the room so others can use it. | ITER-02 |
| Live room board | All rooms live: occupancy (Occupied / Vacant / Unknown), current booking, noise and mode, updated in real time (SignalR). | ITER-02 |
| Sensor control panel | The presenter drives every simulated sensor (occupied / vacant / unknown, noise level, online / offline) from a local control panel, labelled **SIMULATED**. | ITER-03 |
| Noise level | The live board shows a relative noise level (Quiet / Normal / Noisy / Unknown). | ITER-03 |
| Camera stand-in (optional) | A laptop webcam can stand in for the radar: a person in front of it makes the room Occupied. Demo only, images never stored or sent. | ITER-03 |
| Eco / Comfort mode | Empty, unbooked rooms switch to **Eco** after a vacancy time (60 s in the demo); the room's indicator confirms the switch. Occupied, booked-now or booked-soon rooms stay in **Comfort**. Unknown → Comfort (fail-safe). | ITER-04 |
| Sustainability dashboard | Felix sees **estimated** energy saved today (kWh), confirmed Eco hours, room-hours recovered from ghost bookings and CO2e, with the formula and assumptions shown. Employees cannot open it. | ITER-04 |
| Security | Login protection, role checks, CSRF protection, rate limits, strict browser security policy (CSP), per-device MQTT logins and permissions, hardened containers. | ITER-00…04 |

**Honesty rule for the demo:** anything simulated is always labelled SIMULATED. Energy numbers are **estimates** and the CO2e factor is still a placeholder (0.2 kg/kWh) until the team picks a sourced value. We never claim real hardware results we don't have.

## The Infineon board: what we simulate
The planned device in each room is an **Infineon PSoC Edge E84 evaluation kit**. The team has **no kit** (DEC-013), so a Python **device simulator** replaces it. It is a drop-in replacement: same MQTT broker, topics, message schemas, QoS, Last Will, heartbeat and command/ack behaviour as the board would use. Only the device ID (`sim-…` vs `pse84-…`) and `source: simulated` differ, so a real board could replace a simulated one later without backend changes.

| Board capability (PSoC Edge E84 kit) | What SpacePulse uses it for | How we simulate it today | Hardware status |
|---|---|---|---|
| **XENSIV 60 GHz radar** — presence detection | Room occupied / vacant → check-in, ghost release, Eco/Comfort | Per room: **Occupied / Vacant / Unknown** set in the control panel, sent with a confidence value every 10 s and on change. Optional webcam "camera bridge" as a live presence stand-in. | UNVERIFIED |
| **PDM microphone** — sound level (no audio leaves the device) | Relative noise level on the live board | Noise slider per room (dB(A), uncalibrated, "relative level"). Only the number is sent, never audio. | UNVERIFIED |
| **User LED / 4.3" display** — local indicator | Shows Eco or Comfort mode in the room | In-memory Eco/Comfort indicator per device: receives the backend command, executes it, sends an acknowledgement (with dedup, expiry and wrong-device checks). Shown in the panel as "Indicator: Eco (SIMULATED)". Boots in Comfort. | UNVERIFIED |
| **AIROC Wi-Fi + MQTT client** | Connect the device to the platform | Each simulated device is a real MQTT client with its **own login and permissions**: QoS 1, retained status, Last Will, keep-alive 15 s, reconnect with back-off. | UNVERIFIED |
| **Firmware device lifecycle** (heartbeat, boot, faults) | Online/offline status, stale data → Unknown | Heartbeat every 10 s, boot ID + sequence numbers, **online / offline (graceful or silent)** from the panel, simulated reboot. | UNVERIFIED |
| **SNTP time sync** | Correct timestamps | Uses the host clock (always "time synced"). | UNVERIFIED |
| Not simulated / not used | IMU, USB camera on the kit, Ethos-U55 NPU / on-device ML, forgotten-item detection, display UI | Out of scope for the MVP (privacy rule BR-030: no cameras or audio in the product). | — |

**Hardware evidence:** none yet. Every board capability is **UNVERIFIED**. The best possible evidence is a remote Infineon Live Lab session (**HW-REMOTE**); it has not taken place.

## Architecture

![SpacePulse architecture: the PSoC Edge E84 board (planned, not available) is replaced by the device simulator, which talks MQTT to the Mosquitto broker and the .NET backend](assets/spacepulse-architecture.png)

Source: [assets/spacepulse-architecture.svg](assets/spacepulse-architecture.svg).

- **Edge (in the room):** where the PSoC Edge E84 board would sit. Today the **device simulator** (6 virtual devices) sits there, driven by the control panel and optionally the camera bridge. All of it is labelled **SIMULATED**.
- **MQTT broker:** Eclipse Mosquitto. Every device has its own login, and the access rules (ACL) let it publish and read only its own topics: `telemetry`, `status`, `ack` (device → backend) and `cmd` (backend → device).
- **Backend:** one ASP.NET Core (.NET 10) service with clear modules: **Device Integration** (MQTT ingestion, validation, deduplication, commands), **Occupancy** (live room state, stale → Unknown, noise class), **Bookings** (booking, check-in, ghost release, early release), **Energy** (Eco/Comfort rules, indicator commands, kWh estimate), **Rooms**, **Identity**. REST API + SignalR for live updates.
- **Database:** SQLite. Double bookings are blocked by the database itself (each 15-minute slot of a room can be claimed only once).
- **Frontend:** Angular web app (phone and desktop, accessible), served by nginx: Find a room, My bookings, Live board, Devices and Sustainability (facility manager only).
- **Privacy by design:** devices send only results (present / not present, a noise number). No cameras, no audio, no personal tracking in the product. The optional camera bridge is a SIMULATED demo stand-in that runs only on the presenter's laptop; images never leave memory (BR-030a).
- **Runs locally** in containers (Podman) with one start command.

## What is left
| Next step | What it shows | Status |
|---|---|---|
| Daytime run of the booking-dependent Eco tests | Booking keeps a room in Comfort; ghost release → Eco; room-hours recovered on the dashboard | Open (condition GC-ITER04-1; must run during booking hours) |
| Emission factor decision | A sourced CO2e factor, or a clear "placeholder" disclosure | Open — team decision (GC-ITER04-2) |
| Hardening | 7-day mode-history retention, remaining low-severity security items, one flaky test | Planned |
| Demo rehearsal | Rehearsed, repeatable demo script with reset steps, screenshot backup | Planned |
| Real Infineon hardware (stretch) | Remote Infineon Live Lab session showing the board's radar presence demo, labelled **HW-REMOTE** | Best effort — not booked yet |
| EcoPoints & no-show penalties (stretch) | Rewards for reliable users, fair penalties with appeal | Not started |

## Quality in numbers (ITER-04)
- Automated tests: backend **762**, frontend **318**, simulator **313** — all passing.
- Browser end-to-end: **39 passed**, 0 failed, 3 skipped (booking-window tests that only run during the day). API checks **30/30**, MQTT broker permission tests **22/22**, accessibility scans: 0 violations.
- Real-time flow checks: Comfort confirmed **1.2 s** after a room becomes Occupied; Eco confirmed **61 s** after Vacant (60 s demo timer).
- Concurrency: 10 people book the same slot at once → exactly 1 succeeds, 20 rounds in a row.
- Each change was checked by an independent code review, a security review and a UX review before acceptance.

## Ideas for the video (≈ 3 minutes, control-panel flow — all sensor signals are SIMULATED)
1. **Hook (15 s):** "Ever searched for a room while booked rooms sit empty?" Show an empty booked room.
2. **Architecture (15 s):** Show the architecture picture: "This is where the Infineon board goes. We don't have one, so our simulator speaks exactly the same language."
3. **Booking (20 s):** Emma signs in and books **Orion starting now** in two clicks.
4. **The sensor panel (15 s):** Show the control panel — big **SIMULATED** label, one card per room. "This stands in for the Infineon sensor; it only sends *present / not present* and a noise level."
5. **Ghost booking released (30 s):** Leave Orion on **Vacant**. After the grace period (60 s demo setting; 10 min in real use) the booking is released automatically and the live board shows Orion free again.
6. **Room in use is kept (20 s):** Emma books Orion again, then set Orion to **Occupied** → the booking is kept (checked in by presence) and the room goes to **Comfort**.
7. **Fail-safe (15 s):** Set a device to **Offline** → the board shows **Unknown**, the booking is kept as *Unconfirmed*, the mode stays Comfort.
8. **Eco mode (20 s):** Set an unbooked room to **Vacant** → after 60 s the board shows **Eco (confirmed)** and the panel's indicator switches to Eco.
9. **Sustainability (20 s):** Felix opens **Sustainability**: estimated kWh saved, Eco hours, room-hours recovered — "Estimate", with formula and assumptions on screen.
10. **Camera (optional, 20 s):** Switch one room to **Camera**: a person in front of the laptop makes the room Occupied. Privacy notice (BR-030a): demo-only stand-in, SIMULATED, images never stored or sent.
11. **Vision (10 s):** "Plug in a real Infineon PSoC Edge board with radar and microphone — no backend change needed."
