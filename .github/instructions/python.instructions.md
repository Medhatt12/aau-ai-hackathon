---
name: 'Python'
description: 'Conventions for Python simulator, tooling and scripts.'
applyTo: '**/*.py, **/pyproject.toml, **/requirements*.txt'
---
# Python conventions

Procedures: `python-development`, `device-simulation`, `mqtt-integration` skills.

**Project setup**
- `pyproject.toml` as the single project definition; `src/` layout for packages; pinned dependencies with a lock or hashed requirements file; virtual environment per project (never install into the system interpreter).
- Supported Python version declared in `requires-python`; verify it locally before using newer syntax.

**Style and naming**
- PEP 8 via `ruff` (lint + format). `snake_case` functions/modules, `PascalCase` classes, `UPPER_CASE` constants.
- Full type hints on public functions; run a type checker (`mypy` or `pyright`) in CI.
- Prefer `dataclasses`/`pydantic`-style models (per repo choice) for payloads; validate against the contract schema.

**Design**
- Small modules with pure functions for logic; I/O at the edges.
- Configuration through CLI flags and environment variables; no hardcoded hosts, credentials or topic prefixes.
- Deterministic behavior with explicit seeds for any randomness used in scenarios.
- paho-mqtt callbacks run on the network thread: keep them short, hand work to a queue, never block.

**Errors and logging**
- Raise specific exceptions; never bare `except:`; log with `logging` (structured key=value), not `print`, except for CLI user output.
- Do not log credentials or full payloads containing personal data.

**Security**
- Credentials only from environment/secret files excluded from Git; TLS options supported for non-local brokers.

**Testing**
- `pytest` with fixtures; no real network in unit tests (fake client or local broker in integration tests).
- Run `ruff check`, `ruff format --check`, type checker, `pytest`.
