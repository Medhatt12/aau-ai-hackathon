---
name: api-design
description: Designs and reviews HTTP APIs contract-first - REST resources, HTTP method and status code semantics, RFC 9457 problem details and validation errors, pagination/filtering/sorting, idempotency keys for unsafe operations, optimistic concurrency (ETag/If-Match or rowversion), versioning, authorization per endpoint, UTC/ISO 8601 time handling, and OpenAPI as the reviewed contract. Use when adding or changing endpoints, before backend and frontend work in parallel on a feature, when reviewing an API diff, or when clients see inconsistent errors, duplicates or lost updates. Do not use for real-time hub or MQTT messages (integration-contracts) or domain rules (domain-modeling).
argument-hint: "[resource or FEAT-###]"
---

# API Design

## Purpose

Produce APIs that are predictable, safe to retry, hard to misuse and agreed before implementation, so that frontend, backend, simulator and tests can work in parallel against one OpenAPI contract.

## When to use

- New or changed endpoints for a feature; contract needed before parallel UI/backend work.
- Reviewing an API diff or OpenAPI change.
- Defects involving duplicate submissions, lost updates, inconsistent errors or time zone bugs.

Do not use for: SignalR/MQTT message contracts (`integration-contracts`), business invariants (`domain-modeling`), deciding cross-module messaging (`event-driven-design`).

## Prerequisites

- Stories and AC (`US-###-AC<n>`), domain glossary and state machines.
- Existing API conventions in the codebase and `docs/architecture/contracts/` (follow them unless an ADR changes them).
- Security requirements and roles (`docs/security/`).
- Verify the framework version in project files and consult its official docs (minimal APIs/controllers, OpenAPI generation, ProblemDetails support differ by version).

## Procedure

1. **Model resources** from the glossary: plural nouns (`/rooms`, `/bookings`), nesting only for true containment (`/rooms/{roomId}/occupancy`). State transitions that are not plain updates become sub-resources or action resources (`POST /bookings/{id}/check-in`), named after domain commands.
2. **Apply HTTP semantics**: `GET` safe/cacheable, `PUT` full replace idempotent, `PATCH` partial, `DELETE` idempotent, `POST` create/commands. Status codes: `200`, `201` + `Location`, `202` (async accepted), `204`, `400` (malformed), `401`, `403`, `404`, `409` (state conflict, e.g., overlapping booking), `412` (precondition failed), `422` (validation, if the convention uses it), `428` (precondition required), `429`. Document the chosen convention once and use it everywhere.
3. **Errors as RFC 9457 problem details** (`application/problem+json`): `type` (stable URI per error kind), `title`, `status`, `detail`, `instance`, plus extensions: `errors` (field -> messages) for validation, `code` (stable machine code, e.g., `booking.overlap`), `traceId`. Never return stack traces or internal exception text.
4. **Validation**: validate shape at the edge and business rules in the domain; map both to problem details. Reject unknown enum values; define max lengths and ranges in the contract.
5. **Collections**: always paginate (`limit` with max, cursor or `page`), return `nextCursor`/links, define stable default sort. Filtering by explicit query parameters (`?roomId=&from=&to=`), never ad-hoc query languages.
6. **Idempotency** for unsafe operations that clients may retry (create booking, award points): accept an `Idempotency-Key` header, store key + request hash + response for a defined window, return the stored response on replay, `409`/`422` if the same key is reused with a different payload.
7. **Concurrency**: return `ETag` (from a rowversion/concurrency token) on reads; require `If-Match` on updates/deletes of contended resources; respond `412` on mismatch and `428` when missing (if required).
8. **Time**: store and transmit UTC; ISO 8601 with offset or `Z` (`2026-03-01T09:00:00Z`); intervals as `start` inclusive / `end` exclusive; IANA time zone IDs where local display matters; never server-local time.
9. **AuthZ per endpoint**: list required authentication and role/policy for every operation; check resource ownership (a user cancels only their own booking unless admin). Default deny.
10. **Versioning**: additive changes are non-breaking; breaking changes (removed/renamed fields, changed semantics, new required input) need a new major version (`/v2` path or documented header) and a deprecation window, recorded via `integration-contracts`.
11. **Write the OpenAPI document** (contract-first): operations, schemas, examples, error responses, security requirements. Register it as `rest:<name>@v<major>`.
12. **Contract review** with angular-developer (consumer), qa-engineer (testability) and security-engineer (authZ, data exposure) before implementation; then keep generated OpenAPI and the reviewed contract in sync (diff in CI if available).

## Engineering checklist

- [ ] Resource names match the glossary; actions map to domain commands.
- [ ] Each operation lists success and error status codes.
- [ ] All errors use problem details with stable `type`/`code`.
- [ ] Collections are paginated with a max page size and stable sort.
- [ ] Retryable unsafe operations support `Idempotency-Key`.
- [ ] Contended updates use ETag/If-Match (or documented alternative).
- [ ] All timestamps are UTC ISO 8601; intervals are half-open.
- [ ] Every operation declares authN/authZ; ownership checks specified.
- [ ] OpenAPI contract reviewed and registered before implementation.

## Common mistakes

- **`200 OK` with `{ "success": false }`** -> correct status code + problem details.
- **Verbs in paths for CRUD** (`/getBookings`) -> resources + methods; commands only for real domain actions.
- **Returning entities** (EF types, internal fields) -> explicit response DTOs.
- **Unbounded lists** -> pagination with max limit.
- **Double booking on retry/double-click** -> idempotency key plus DB uniqueness/overlap constraint.
- **Local time strings without offset** -> UTC with `Z`.
- **Authorization only in the UI** -> enforce in the API per operation.

## Output contract

- OpenAPI contract and contract page `docs/architecture/contracts/rest-<name>-v<major>.md` (architect approves; see `integration-contracts`).
- Endpoint table: method, path, purpose, request, responses, auth policy, idempotency, concurrency, linked AC IDs.
- Review findings use `BLOCKER`/`CRITICAL`/`MAJOR`/`MINOR`/`SUGGESTION`.

## Verification

- OpenAPI document validates against the OpenAPI specification (run the repository's linter/validator if present).
- Integration tests cover: success, validation error (problem details shape), `401/403`, `404`, `409`, idempotent replay, `412` on stale ETag.
- Generated OpenAPI from the running app matches the reviewed contract (no undocumented operations).
- Frontend client compiles against the contract types.

## References

- RFC 9457 Problem Details for HTTP APIs: https://www.rfc-editor.org/rfc/rfc9457
- RFC 9110 HTTP Semantics: https://www.rfc-editor.org/rfc/rfc9110
- OpenAPI Specification: https://swagger.io/specification/
- ASP.NET Core web APIs: https://learn.microsoft.com/aspnet/core/web-api/
- Microsoft REST API guidelines: https://github.com/microsoft/api-guidelines
- Repository: [engineering-standards.md](../../../docs/engineering/engineering-standards.md), [security-review-report.md](../../../docs/templates/security-review-report.md)
- Related skills: [integration-contracts](../integration-contracts/SKILL.md), [domain-modeling](../domain-modeling/SKILL.md)
