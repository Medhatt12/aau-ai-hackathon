# Acceptance criteria guide and template

Each criterion has an ID `US-###-AC<n>`, is independently testable, and states an observable outcome.

```gherkin
US-###-AC1
Given <precondition with concrete data>
  And <additional context>
When <single action or event>
Then <observable outcome with measurable values>
  And <side effect: persisted state, notification, event>
```

Checklist for every story:
- [ ] Happy path
- [ ] At least one failure/validation case
- [ ] Authorization case (who may NOT do it)
- [ ] Boundary values (times, capacities, limits)
- [ ] Real-time/stale-data behavior where relevant (`unknown` state)
- [ ] Non-functional criteria with numbers (e.g. "update visible within 2 s at p95")
- [ ] No implementation details (no table names, class names)

Example:
```gherkin
US-012-AC2
Given room "Orion" is booked 10:00–11:00 by user A
When user B requests "Orion" 10:30–11:30
Then the booking is rejected with reason "Room already booked"
  And no booking for user B is persisted
```
