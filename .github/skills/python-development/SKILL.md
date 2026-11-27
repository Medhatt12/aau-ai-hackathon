---
name: python-development
description: Procedure for building typed, reproducible Python tools and services - pyproject.toml with src/ layout, virtual environment, pinned dependencies, type hints checked by mypy or pyright, ruff lint and format, pytest, CLI via argparse or typer per repo convention, paho-mqtt threading model (callbacks on the network thread) vs asyncio, logging, configuration from environment/CLI, and seeded randomness for reproducible simulations. Use when creating or changing Python code such as device/telemetry simulators, data scripts, test utilities or ML/edge tooling; or when fixing Python review findings. Not for MQTT topic/payload contract design (owned by iot-engineer/architect contracts).
argument-hint: <task-id or package/script name>
---

# Python Development

## Purpose

Produce Python code that installs the same way on every machine, is type-checked and linted, and behaves deterministically when it simulates the world (e.g. a SpacePulse device simulator publishing occupancy telemetry). It prevents the typical failures: global pip installs, untyped dict soup, blocking work inside MQTT callbacks, and non-reproducible random scenarios. Typical agents: `python-developer` (owner), `iot-engineer`, `edge-ai-engineer`, `qa-engineer`, `code-reviewer`.

## When to use

- New Python package, CLI or simulator; changes to an existing one.
- Adding MQTT publish/subscribe logic in Python.
- Fixing lint/type/test failures or `REV-*` findings in Python code.

Do not use for:
- Defining MQTT topics, payload schemas, QoS/retain policy → contracts in `docs/architecture/contracts/` (architect, iot-engineer detail).
- Python style rules → `.github/instructions/python.instructions.md` (not repeated here).

## Prerequisites

- Work assignment with allow-list and AC IDs; relevant contracts (`mqtt:<name>@v<major>`).
- Python version from `pyproject.toml` (`requires-python`) / `.python-version`; baseline in [technology-baseline.md](../../../docs/engineering/technology-baseline.md). Verify library APIs (e.g. paho-mqtt major version callback signatures) against the version pinned in the repo.
- If no project structure exists, create it per step 1 and record the decision in the completion report.

## Procedure

1. **Layout.** `pyproject.toml` (build backend, metadata, tool config for ruff/mypy/pytest), `src/<package>/`, `tests/`, `README.md` with run instructions. Entry points via `[project.scripts]`.
2. **Environment.** Create a project-local virtual environment (`python -m venv .venv` or the repo's tool, e.g. uv). Never install into the global interpreter. `.venv/` is git-ignored.
3. **Dependencies.** Declare direct dependencies in `pyproject.toml`; pin the resolved set in a lock file the repo uses (`uv.lock`, `requirements.lock`/`requirements.txt` with hashes). Separate dev dependencies (pytest, ruff, mypy).
4. **Types.** Annotate all public functions and module-level data. Model messages with `dataclass(frozen=True)`/`TypedDict`/pydantic per repo; use `Literal`/`Enum` for closed sets. Run mypy (`strict = true` or a documented subset) or pyright; no blanket `# type: ignore` (use codes: `# type: ignore[attr-defined]` with reason).
5. **Configuration.** Precedence: CLI args > environment variables > defaults. Parse once at startup into a typed config object; validate (ranges, URLs) and fail fast with a clear message. Secrets (broker passwords) only from environment, never printed.
6. **CLI.** Use the repo's choice (argparse or typer). Provide `--help` text, sensible defaults, `--seed`, `--log-level`, and non-zero exit codes on failure.
7. **MQTT concurrency model.** With paho-mqtt, `loop_start()` runs a network thread and callbacks (`on_connect`, `on_message`) execute on it: keep callbacks short — parse, validate, enqueue (`queue.Queue`) — and do work in the main/worker thread. Subscribe inside `on_connect` so subscriptions are restored after reconnect. Use `reconnect_delay_set` and handle `rc` codes. Set client ID, keepalive, QoS and retain exactly per contract; set a last-will message if the contract defines availability topics. If the rest of the program is asyncio, bridge via `loop.call_soon_threadsafe` or use an asyncio-native client — do not call asyncio APIs from the paho thread.
8. **Timing.** Use `time.monotonic()` for intervals, UTC `datetime.now(timezone.utc)` ISO-8601 for payload timestamps. Avoid drift by scheduling from a start time rather than `sleep(interval)` after work.
9. **Reproducible randomness.** Create `rng = random.Random(seed)` (or `numpy.random.default_rng(seed)`) and pass it explicitly; never use the module-level `random` state. Log the seed at startup. Label simulated data per contract (e.g. `source: "SIMULATED"`) so it is never mistaken for hardware evidence.
10. **Logging.** `logging.getLogger(__name__)`; configure handlers only in the entry point; structured key=value or JSON per repo; no `print` for diagnostics.
11. **Graceful shutdown.** Handle `KeyboardInterrupt`/SIGTERM: stop publishing, `disconnect()`, `loop_stop()`, flush logs.
12. **Tests.** pytest for pure logic (payload building, scenario generation with fixed seed → golden output), config parsing, and callback handlers called directly. Broker integration tests are marked (`@pytest.mark.integration`) and skipped when no broker is configured, never silently passed.
13. **Verify** (below) and write the completion report.

## Engineering checklist

- [ ] `pyproject.toml` + `src/` layout; installs with `pip install -e .[dev]` (or repo tool) in a fresh venv.
- [ ] Dependencies locked; dev deps separated.
- [ ] Type checker passes with the repo's strictness; no unexplained ignores.
- [ ] `ruff check` and `ruff format --check` clean.
- [ ] MQTT callbacks do no blocking I/O; subscriptions restored on reconnect.
- [ ] All randomness from a seeded generator; seed logged and settable via CLI.
- [ ] Payloads validated against the contract version; simulated data labeled.
- [ ] Secrets only from environment; never logged.

## Common mistakes

- **`time.sleep()` or HTTP calls inside `on_message`** → blocks the network thread, keepalive fails; enqueue and process elsewhere.
- **Subscribing once after `connect()`** → lost after reconnect; subscribe in `on_connect`.
- **`random.random()` everywhere** → non-reproducible runs; inject a seeded `Random`.
- **Naive `datetime.now()`** → ambiguous timestamps; use timezone-aware UTC.
- **Requirements without versions** → different behavior per machine; lock.
- **Catching `Exception` and continuing silently** → log with context and exit non-zero for fatal errors.

## Output contract

- Package/CLI code, `pyproject.toml`, lock file and tests in allow-listed paths; README section with exact run command and example output.
- Completion report per [completion-report.md](../../../docs/templates/completion-report.md) with actual command outputs; simulator evidence labeled `SIMULATED`.

## Verification

```bash
python -m venv .venv && . .venv/bin/activate   # Windows: .venv\Scripts\Activate.ps1
pip install -e ".[dev]"                         # or the repo's tool (e.g. uv sync)
ruff check . && ruff format --check .
mypy src                                         # or pyright
pytest -q
```

- Run the CLI twice with the same `--seed` and confirm identical payload sequences (diff the logs/output).
- If a broker is available, run against it and capture received messages with a subscriber as evidence.

## References

- Python documentation: https://docs.python.org/3/
- Packaging guide (pyproject): https://packaging.python.org/
- venv: https://docs.python.org/3/library/venv.html
- typing: https://docs.python.org/3/library/typing.html
- logging: https://docs.python.org/3/library/logging.html
- mypy: https://mypy.readthedocs.io/
- Ruff: https://docs.astral.sh/ruff/
- pytest: https://docs.pytest.org/
- Eclipse Paho Python client: https://eclipse.dev/paho/files/paho.mqtt.python/html/index.html
- Repository: [technology-baseline.md](../../../docs/engineering/technology-baseline.md), [engineering-standards.md](../../../docs/engineering/engineering-standards.md)
