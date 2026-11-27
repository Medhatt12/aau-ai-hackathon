---
name: threat-modeling
description: Lightweight, maintained threat model for a system - Mermaid data flow diagram, assets, trust boundaries (e.g. browser to API, device to broker, broker to backend, simulator, admin tooling), STRIDE per boundary, privacy threats with a LINDDUN-lite pass, threats mapped to mitigations and to a verification test, risk rating, and update triggers, kept in docs/security/threat-model.md. Use when starting a product or major feature, adding a trust boundary, data type, device type or external integration, before a security review lacks a current model, after a security incident or CRITICAL finding, or when deciding which security controls and tests are required.
argument-hint: <system or FEAT-###> [changed boundary]
---

# Threat Modeling

## Purpose

Security controls are only justified if they answer concrete threats at concrete boundaries. This skill produces a small, living threat model that links every significant threat to a mitigation and to a test, so reviews and QA can check controls instead of guessing, and privacy risks (especially from sensors) are handled deliberately.

## When to use

- New product/architecture baseline or new feature with a new boundary or data type (primary agent: `security-engineer`; input from `architect`, `iot-engineer`, `product-owner`).
- New external integration, device class, sensor modality, or admin capability.
- `security-review` finds the model missing or outdated; after incidents.
- Do not use for: reviewing a concrete diff (use `security-review`), architecture design itself (use `architecture-design`), general risk tracking (orchestrator's risk register).

## Prerequisites

- Architecture overview and contracts (`docs/architecture/overview.md`, `docs/architecture/contracts/`), ADRs.
- Product data inventory: which personal, booking, sensor and device data exists.
- Existing `docs/security/threat-model.md` (update, do not replace).
- If architecture docs are missing, derive the flows from code/config, mark them `ASSUMED`, and ask the `architect` to confirm.

## Procedure

1. **Scope.** State the system version/commit and features covered; list what is out of scope.
2. **Data flow diagram** in Mermaid: external entities (user browser, admin, device, simulator, identity provider), processes (API, real-time hub, MQTT ingress, workers), data stores (DB, broker persistence, logs), flows labelled with protocol and data; draw trust boundaries as subgraphs.

   ```mermaid
   flowchart LR
     subgraph Internet
       B[Browser]
     end
     subgraph Edge["Room / device boundary"]
       D[Device]
       S[Simulator]
     end
     subgraph Backend
       API[API + hub]
       ING[MQTT ingress]
       DB[(Database)]
     end
     BR[MQTT broker]
     B -- HTTPS/WSS: bookings, live state --> API
     D -- MQTT/TLS: derived telemetry --> BR
     S -- MQTT: simulated telemetry --> BR
     BR -- MQTT: subscribed topics --> ING
     API -- MQTT: commands --> BR
     ING --> DB
     API --> DB
   ```

3. **Assets.** List with sensitivity: user identities/tokens, bookings (personal data), organization/tenant data, device credentials, derived sensor data (occupancy can reveal presence patterns), commands to actuators, model artifacts, logs.
4. **Trust boundaries.** At minimum: browser↔API/hub, device↔broker, simulator↔broker, broker↔backend, backend↔database, admin↔system, CI/CD↔environments. For each record authentication, authorization and transport protection.
5. **STRIDE per boundary.** For each boundary, consider Spoofing, Tampering, Repudiation, Information disclosure, Denial of service, Elevation of privilege. Record only credible threats, e.g. "spoofed device publishes vacant for another room", "cross-tenant read via booking ID", "flooding ingress with oversized messages", "user joins another org's hub group".
6. **Privacy pass (LINDDUN-lite).** Check Linkability, Identifiability, Non-repudiation (unwanted), Detectability, Disclosure, Unawareness, Non-compliance for sensor and booking data. Required baseline controls: no raw audio/video/images leave the device, no facial recognition, derived data only, data minimization, retention limits, transparency notice in rooms.
7. **Mitigation and verification.** For each threat: mitigation (control + where implemented), verification test (automated test name, scanner, or manual check), owner, status (`OPEN` | `MITIGATED` | `ACCEPTED` | `TRANSFERRED`).
8. **Risk rating.** Likelihood (Low/Medium/High) × Impact (Low/Medium/High) → rating; map High/High to `CRITICAL`, High/Medium to `MAJOR` for tracking. Accepted risks require a named decision owner and `DEC-###`/`RISK-###` reference via the `orchestrator`.
9. **Safety boundary.** Record that hardware prototypes do not control mains equipment or building safety systems, and that commands are limited to safe actuators; any change to this is a new threat-model trigger and human decision.
10. **Update triggers.** List in the document: new trust boundary, new data type or sensor modality, new external integration or identity provider, new actuator command, change in hosting/exposure, security incident, CRITICAL finding.
11. **Hand over.** Send new required controls as requirement proposals to `product-owner`/`architect` and test needs to `qa-engineer`; open items become risk candidates for the `orchestrator`.

## Engineering checklist

- [ ] Mermaid DFD renders and shows all trust boundaries.
- [ ] Assets listed with sensitivity.
- [ ] Every boundary has STRIDE analysis with credible threats only.
- [ ] LINDDUN-lite privacy pass completed for sensor and personal data.
- [ ] Every threat has mitigation, verification test, owner, status and rating.
- [ ] Accepted risks reference a decision (`DEC-###`/`RISK-###`).
- [ ] Update triggers and last-reviewed commit/date recorded.

## Common mistakes

- Generic threat lists copied from the internet → only threats tied to a boundary in this DFD.
- Mitigation without a test → add the verifying test or check, or status stays `OPEN`.
- Forgetting the simulator and admin tools as clients with credentials → model them as entities.
- Treating derived occupancy data as non-personal → presence patterns can identify people; rate accordingly.
- Rewriting the model from scratch each time → update sections and keep history.
- Modeling only the backend → include device, broker and CI/CD boundaries.

## Output contract

- `docs/security/threat-model.md` (writer: `security-engineer`) with sections: scope & version, DFD (Mermaid), assets, trust boundaries, threat table (ID `TM-##`, boundary, STRIDE/LINDDUN category, description, mitigation, verification, owner, rating, status), privacy summary, safety boundary, update triggers, change log.
- Risk candidates for the orchestrator ([risk-register.md](../../../docs/templates/risk-register.md)); architecture-relevant mitigations proposed as ADRs ([adr.md](../../../docs/templates/adr.md)) via `architect`.

## Verification

- Every boundary in the DFD appears in the threat table; every `MITIGATED` threat names an existing test or check that passes.
- `security-review` of the next related change can trace its checks to threat IDs.
- Mermaid block renders without errors in the repository viewer.

## References

- https://owasp.org/www-community/Threat_Modeling
- https://owasp.org/www-project-top-ten/
- https://owasp.org/API-Security/
- https://linddun.org/
- https://mermaid.js.org/syntax/flowchart.html
- [collaboration-protocol.md](../../../docs/agents/collaboration-protocol.md)
