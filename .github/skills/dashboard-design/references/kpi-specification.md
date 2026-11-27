# KPI Specification Template

Copy one block per KPI into the feature's UX specification (dashboard section). Every field is required; write `[NEEDS DECISION]` and raise it to the product-owner when unknown — never guess a formula or target.

| Field | Value |
|---|---|
| KPI ID / name | e.g. `KPI-NOSHOW-RATE` — No-show rate |
| Audience | Who reads it |
| Question answered | The decision this supports |
| Formula | e.g. `count(bookings auto-released for no check-in) / count(bookings with start in window)` |
| Unit / format | %, kWh, minutes; decimals; rounding rule |
| Source fields | Contract IDs and fields (e.g. `http:bookings@v1` `status`, `startUtc`) |
| Aggregation and window | e.g. per floor, rolling 7 days, calendar day in org time zone |
| Filters honored | org, building, floor, room type, time range |
| Freshness | Update interval and max acceptable age before "stale" |
| Value class | `measured` / `estimated` / `simulated` (label shown in UI) |
| Method and baseline (estimated only) | How computed, compared to what, key assumptions, uncertainty |
| Target / thresholds | Values and who approved them (`BR-###` / `DEC-###`) |
| Empty / partial behavior | What shows when no data or partial coverage |
| Owner | Agent/role accountable for the definition |

## Worked example (illustrative)

| Field | Value |
|---|---|
| KPI ID / name | `KPI-EST-ENERGY-SAVED` — Estimated energy saved by auto-release |
| Audience | Sustainability lead |
| Question answered | Is ghost-booking release reducing energy use enough to keep the policy? |
| Formula | `Σ (released_minutes × room_baseline_kW / 60)` per period |
| Unit / format | kWh, 0 decimals; show "≈" prefix |
| Source fields | `http:analytics@v1` `releasedMinutes`; room config `baselineKw` |
| Aggregation and window | Per building, calendar week |
| Filters honored | org, building, time range |
| Freshness | Hourly; stale after 3 h |
| Value class | `estimated` |
| Method and baseline | Assumes HVAC/lighting would have run at baseline kW for the released time; excludes partial-hour sensor gaps |
| Target / thresholds | `[NEEDS DECISION]` |
| Empty / partial behavior | "No released bookings in this period"; coverage "n of m rooms with baseline configured" |
| Owner | product-owner |
