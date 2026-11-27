# SpacePulse — Business Rules

| Field | Value |
|---|---|
| Owner | product-owner |
| Status | DRAFT — awaiting human approval (INIT-T01) |
| Version | 1 (2026-11-27) |

Rules are single, testable statements. Acceptance criteria reference rules by ID. Timer values are **production defaults**; environments may override them only via BR-014. "Active booking" = status `Confirmed` or `CheckedIn`.

## Organization, access and visibility
| ID | Rule | Referenced by |
|---|---|---|
| BR-001 | The MVP serves exactly **one organization**. All users, rooms and devices belong to it. No tenant administration exists (proposed DEC-003). | US-002 |
| BR-002 | Roles: **Employee** (book, cancel, check in, release own bookings; see own EcoPoints) and **FacilityManager** (all Employee rights plus: cancel any booking with a reason, see all booking details, decide appeals, see device health, run demo scenarios). Every action is authorized on the backend. | US-002, US-006, US-012, US-013 |
| BR-009 | Booking visibility: other Employees see only "Booked" and the time span; booker name and title are visible only to the booker and FacilityManagers. | US-009, US-003 |

## Booking
| ID | Rule | Referenced by |
|---|---|---|
| BR-003 | Times are stored in UTC and displayed in the organization timezone (default Europe/Vienna, `ASSUMPTION`). Booking start and end are aligned to **15-minute** boundaries. | US-004 |
| BR-004 | Booking duration: minimum **15 min**, maximum **4 h**. | US-004 |
| BR-005 | A booking may start no earlier than the start of the **current** 15-minute slot and no later than **14 days** ahead. Bookings must lie within bookable hours **07:00–22:00**, every day, organization timezone (configurable; v2, UXQ-04). | US-004 |
| BR-006 | **Conflict:** two active bookings for the same room must not overlap. Intervals are half-open `[start, end)`, so back-to-back bookings are allowed. Cancelled, auto-released and early-released bookings do not block time after their effective end. Enforced server-side and safe under concurrent requests. | US-003, US-005 |
| BR-007 | A user may not hold two **overlapping** active bookings (in any rooms) and may hold at most **5** active future bookings. | US-004 |
| BR-008 | Attendee count must be between 1 and the room capacity. | US-003, US-004 |
| BR-010 | **Cancellation:** the booker (or a FacilityManager, with reason) may cancel a `Confirmed` booking before its start. Cancellation never causes a penalty or a reward. After start, the only way to end early is early release (BR-015). | US-006 |

## Check-in, ghost bookings and release
| ID | Rule | Referenced by |
|---|---|---|
| BR-011 | **Check-in window:** from **10 min before start** until **start + grace period**. Grace period default **10 min**. For a booking created after its start time, the window starts at creation time and the grace expiry is creation time + grace period. A booking is checked in by (a) the booker's manual check-in inside the window, or (b) a room occupancy state `Occupied` **received by the backend** inside the window (presence check-in). All window, staleness and verification decisions use **backend receive time**, not device timestamps (v2, aligned with ADR-0006). A manual check-in always overrides sensor data. | US-011, US-012 |
| BR-012 | **Ghost booking:** an active booking with no check-in at grace expiry. It is **Verified** only if, for that room, occupancy was known (not Unknown) for **≥ 80 %** of the check-in window, never `Occupied` in the window, `Vacant` at grace expiry, **and** no message in the window was flagged for clock skew (> 5 s), arrived late or out of order, and the device did not reboot (new boot ID) in the window. Otherwise it is **Unverified** (never penalized, not auto-released per BR-013). (v2, security F-05) | US-011, US-017 |
| BR-013 | **Auto-release:** a Verified ghost booking is set to `Auto-Released` within **60 s** of grace expiry; its effective end becomes the release time and the room is bookable for the remaining time. An Unverified ghost booking is **not** released; it is flagged "Unconfirmed — sensor unknown" and stays active (proposed DEC-006). Auto-release is idempotent and survives backend restarts. | US-011 |
| BR-014 | **Demo time compression:** grace period, check-in lead time, stale threshold and Eco timers are configurable per environment. Non-default values must be displayed in the UI (booking details / footer) and stated in the demo script (proposed DEC-008). | US-011 |
| BR-015 | **Early release:** the booker (or a FacilityManager) may release a `CheckedIn` booking before its end. Effective end = release time; the room is immediately bookable. The release is **reward-eligible** if ≥ **15 min** of the booking remain and the booking was checked in for ≥ **10 min**. | US-013, US-016 |

## Sensor data
| ID | Rule | Referenced by |
|---|---|---|
| BR-016 | **Unknown handling:** a room's occupancy is `Unknown` when it has no assigned device, or no valid occupancy telemetry was received for > **30 s**. `Unknown` is never treated as `Vacant`, free or 0: it never triggers auto-release, a penalty, a reward or an Eco switch. | US-008, US-009, US-011 |
| BR-017 | Devices publish at least every **10 s** (staleness threshold 30 s, BR-016). Devices send **derived results only** (binary occupancy state, noise level, potential-item flag; **no people count in the MVP**, v2) validated against the published contract; invalid, unknown-device or out-of-order (older than last accepted) messages are discarded. Raw occupancy events are retained **7 days**; aggregates without personal data may be kept longer. | US-007, US-008 |
| BR-018 | **Evidence labelling:** every sensor-derived value carries its source class (`SIMULATED`, `HW-PHYSICAL`, `HW-REMOTE`) and the UI shows it. Simulated data is never presented as physical. | US-007, US-009, US-015 |
| BR-030 | **Privacy baseline:** no cameras, no facial recognition, no person identification or per-person tracking; no raw audio, video or images are transmitted or stored. Occupancy is room-level. | US-007, US-015, US-025, US-027 |

## EcoPoints and reliability
| ID | Rule | Referenced by |
|---|---|---|
| BR-019 | **Rewards:** +5 for check-in inside the window (once per booking); +10 for a reward-eligible early release (BR-015). Maximum **30** reward points per user per calendar day. | US-016 |
| BR-020 | **Penalties:** −15 **only** for a **Verified** ghost booking (BR-012). No penalty for Unverified ghost bookings, cancellations (any time) or devices offline. Maximum one penalty per user per calendar day. The balance never goes below 0. Each penalty stores an **immutable evidence snapshot** (check-in window, known-data %, state at expiry, device and boot IDs, quality flags, evidence class, rule version). Penalties are behind a feature flag that is **off by default** and may be enabled only after the appeal workflow (US-019, BR-021) is `VERIFIED`. (v2, security F-05) | US-017 |
| BR-021 | **Appeal / fairness:** the user may appeal a penalty within **7 days** with a reason (≤ 500 characters). A FacilityManager decides *Upheld* or *Rejected*, seeing the occupancy evidence for the check-in window. *Upheld* adds a compensating ledger entry (+15) and marks the ghost booking "Overturned". A penalty is automatically reversed if a FacilityManager marks the room's device as faulty for that window. | US-019 |
| BR-022 | **Ledger and visibility:** EcoPoints form an append-only ledger (entries are never edited or deleted; corrections are compensating entries), each linked to a booking and a rule ID. Balances, history and penalties are visible only to the user and FacilityManagers; no public ranking of penalties. | US-016, US-017, US-018 |
| BR-023 | **Booking reliability score:** share of the user's last 20 ended bookings that were checked in or cancelled ≥ 15 min before start. Shown as "Not enough data" below 5 bookings. Visible only to the user and FacilityManagers; not used for automatic restrictions in this release. | US-018 |

## Energy and sustainability
| ID | Rule | Referenced by |
|---|---|---|
| BR-024 | **Eco/Comfort:** a room goes to **Eco** when occupancy has been known `Vacant` for ≥ **10 min** and no active booking starts within **15 min**. It goes to **Comfort** immediately when `Occupied`, when a booking starts within 15 min (pre-conditioning), or when occupancy is `Unknown` (fail-safe, proposed DEC-007). Switches to Eco happen at most once per **5 min** per room. | US-020 |
| BR-025 | **Actuation safety:** mode commands target only a simulated indicator or a low-voltage indicator (LED/display) on a development kit — never mains-powered equipment or building/safety systems. A commanded mode is shown as "pending" until acknowledged; timeout **5 s**, **2** retries, then "Unconfirmed". | US-020, US-021, US-022 |
| BR-026 | **Estimated savings:** kWh_est = Σ rooms (Eco hours × room power delta kW). Default power delta 0.5 kW per room and emission factor are **configured assumptions** shown next to the figure. All savings are labelled "Estimate"; no accuracy claim. | US-023 |

## Discovery and AI features
| ID | Rule | Referenced by |
|---|---|---|
| BR-027 | **Lost & Found privacy:** the device reports only "potential item left" with confidence, room and time — no image. A notification is sent (in-app only) when confidence ≥ **0.7** (configurable) and only to the booker of the most recent booking in that room that ended ≤ **30 min** before detection; if none, only FacilityManagers see a room-level alert. Messages never reveal other users' identities. Alerts and their resolution are deleted after **7 days**. | US-027, US-028 |
| BR-028 | **Quiet Zones:** the noise level is computed on the device; only a level value per ≥ 10 s interval is transmitted. Classes: **Quiet** < 45 dB(A), **Moderate** 45–60 dB(A), **Loud** > 60 dB(A). A room is a Quiet Zone when the median of the last 5 min is Quiet. Noise data older than 60 s is `Unknown`. Uncalibrated sensors are labelled "relative level". | US-025, US-026 |
| BR-029 | **Smart Room Match:** candidates must be available for the whole requested slot and have capacity ≥ attendees and the required equipment. Ranking: (1) smallest sufficient capacity, (2) quiet preference using current noise class, (3) lowest room name (deterministic). Each recommendation shows ≥ 2 human-readable reasons; Unknown noise is shown as Unknown, never as Quiet. | US-024 |

## Data retention
| ID | Rule | Referenced by |
|---|---|---|
| BR-032 | **Retention** (v2, security F-04): bookings are deleted **90 days** after their end; appeals 90 days after decision; EcoPoints ledger entries older than 90 days are consolidated into one carry-over entry per user (the only permitted exception to BR-022); penalty evidence snapshots are deleted with their ledger entry. Application logs are kept **≤ 7 days** and contain no personal data beyond pseudonymous user IDs. Occupancy events: 7 days (BR-017); Lost & Found: 7 days (BR-027). | US-001, US-006 |

## Notifications
| ID | Rule | Referenced by |
|---|---|---|
| BR-031 | Notifications are in-app only in this release (no e-mail/push) and contain no data about other users. | US-014, US-027 |

## Changelog
| Date | Change |
|---|---|
| 2026-11-27 | v1 created (INIT-T01). |
| 2026-11-27 | v2 (INIT-T01-c1, before approval): BR-005 bookable hours (UXQ-04); BR-011 receive time + manual override (ADR-0006); BR-012 skew/late/reboot ⇒ Unverified and BR-020 evidence snapshot + feature flag (security F-05); BR-017 10 s publish, no people count (IoT); BR-032 retention added (security F-04). |
