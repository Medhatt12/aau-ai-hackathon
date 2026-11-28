#!/usr/bin/env python3
"""Validate MQTT contract fixtures against their JSON Schemas (mqtt:<name>@v1).

Rules:
  * every  mqtt-<contract>-v1-valid-*.json   fixture MUST pass its schema;
  * every  mqtt-<contract>-v1-invalid-*      fixture MUST be rejected, either by a JSON
    parse error or by a schema error -- unless it is listed in SEMANTIC_ONLY, in which
    case it encodes a rule JSON Schema cannot express (topic/registry/clock/command
    tracker context). Those are reported as SKIPPED and must still be well-formed,
    schema-valid JSON (otherwise the fixture would not test the semantic rule at all).
  * stale SEMANTIC_ONLY entries, unknown contracts and unrecognised file names are failures.

Usage:  py scripts/validate_mqtt_contracts.py [--verbose]
Exit:   0 = consistent, 1 = any mismatch, 2 = setup error (missing dependency/dirs).
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

try:
    from jsonschema import Draft202012Validator, FormatChecker
    from jsonschema.exceptions import SchemaError
except ImportError:  # pragma: no cover
    print("ERROR: jsonschema not installed. Run: py -m pip install --user -r scripts/requirements-contracts.txt")
    sys.exit(2)

REPO_ROOT = Path(__file__).resolve().parent.parent
CONTRACTS_DIR = REPO_ROOT / "docs" / "architecture" / "contracts"
SCHEMAS_DIR = CONTRACTS_DIR / "schemas"
FIXTURES_DIR = CONTRACTS_DIR / "fixtures"

# Invalid fixtures whose rejection needs context beyond the payload (see fixtures/README.md,
# "invalid-backend-rule"). File name -> one-line reason. Checked by the consumer, not here.
SEMANTIC_ONLY: dict[str, str] = {
    "mqtt-telemetry-v1-invalid-i09-room-mismatch.json":
        "I-09 room_mismatch: payload roomId differs from device registry entry (backend ingress test)",
    "mqtt-telemetry-v1-invalid-i12-source-registry-mismatch.json":
        "I-12 source_mismatch: payload source contradicts registry evidence class (backend ingress test)",
    "mqtt-command-v1-invalid-c03-wrong-device.json":
        "C-03 wrong_device: payload deviceId differs from topic {deviceId} (device/simulator test)",
    "mqtt-command-v1-invalid-c04-expired.json":
        "C-04 expired: expiresAt already past on device's synced clock (device/simulator test)",
    "mqtt-ack-v1-invalid-a04-unknown-command.json":
        "A-04 unknown_command: commandId not in backend command tracker (backend test)",
    "mqtt-ack-v1-invalid-a05-identity-mismatch.json":
        "A-05 identity: payload deviceId differs from topic {deviceId} (backend test)",
}

NAME_RE = re.compile(r"^mqtt-(?P<contract>[a-z]+)-v(?P<major>\d+)-(?P<kind>valid|invalid)-.+\.(json|txt)$")


def load_validators() -> dict[str, Draft202012Validator]:
    validators: dict[str, Draft202012Validator] = {}
    for path in sorted(SCHEMAS_DIR.glob("mqtt-*-v*.schema.json")):
        key = path.name[: -len(".schema.json")]  # e.g. mqtt-ack-v1
        schema = json.loads(path.read_text(encoding="utf-8"))
        Draft202012Validator.check_schema(schema)
        validators[key] = Draft202012Validator(schema, format_checker=FormatChecker())
    return validators


def parse(path: Path):
    """Return (payload, None) or (None, parse-error message)."""
    try:
        return json.loads(path.read_text(encoding="utf-8")), None
    except (json.JSONDecodeError, UnicodeDecodeError) as exc:
        return None, f"JSON parse error: {exc}"


def schema_errors(validator: Draft202012Validator, payload) -> list[str]:
    errs = sorted(validator.iter_errors(payload), key=lambda e: list(e.absolute_path))
    out = []
    for e in errs:
        where = "/".join(str(p) for p in e.absolute_path) or "<root>"
        out.append(f"{where}: {e.message}")
    return out


def main(argv: list[str]) -> int:
    verbose = "--verbose" in argv or "-v" in argv
    if not SCHEMAS_DIR.is_dir() or not FIXTURES_DIR.is_dir():
        print(f"ERROR: missing {SCHEMAS_DIR} or {FIXTURES_DIR}")
        return 2
    try:
        validators = load_validators()
    except (SchemaError, json.JSONDecodeError) as exc:
        print(f"FAIL schema itself is invalid: {exc}")
        return 1

    valid_passed = invalid_rejected = semantic_skipped = 0
    failures: list[str] = []
    seen: set[str] = set()

    fixtures = sorted(p for p in FIXTURES_DIR.iterdir() if p.is_file() and p.name.startswith("mqtt-"))
    for path in fixtures:
        name = path.name
        seen.add(name)
        m = NAME_RE.match(name)
        if not m:
            failures.append(f"{name}: file name does not follow mqtt-<contract>-v<major>-valid|invalid-<name>.json|.txt")
            continue
        key = f"mqtt-{m['contract']}-v{m['major']}"
        validator = validators.get(key)
        if validator is None:
            failures.append(f"{name}: no schema {key}.schema.json")
            continue
        payload, perr = parse(path)

        if m["kind"] == "valid":
            if name in SEMANTIC_ONLY:
                failures.append(f"{name}: valid fixture must not be in SEMANTIC_ONLY")
                continue
            if perr:
                failures.append(f"{name}: valid fixture is not JSON ({perr})")
                continue
            errs = schema_errors(validator, payload)
            if errs:
                failures.append(f"{name}: valid fixture fails schema: " + "; ".join(errs))
            else:
                valid_passed += 1
                if verbose:
                    print(f"PASS     {name}")
            continue

        # invalid fixture
        if name in SEMANTIC_ONLY:
            # Must be well-formed and schema-valid, otherwise it does not isolate the semantic rule.
            if perr:
                failures.append(f"{name}: SEMANTIC_ONLY fixture is not JSON ({perr}); remove from allow-list")
                continue
            errs = schema_errors(validator, payload)
            if errs:
                failures.append(
                    f"{name}: SEMANTIC_ONLY fixture is already schema-invalid (stale allow-list entry): "
                    + "; ".join(errs))
                continue
            semantic_skipped += 1
            print(f"SKIPPED  {name} (semantic, checked by consumer): {SEMANTIC_ONLY[name]}")
            continue
        if perr:
            invalid_rejected += 1
            if verbose:
                print(f"REJECTED {name}: {perr}")
            continue
        errs = schema_errors(validator, payload)
        if errs:
            invalid_rejected += 1
            if verbose:
                print(f"REJECTED {name}: " + "; ".join(errs))
        else:
            failures.append(f"{name}: invalid fixture PASSES schema and is not in SEMANTIC_ONLY")

    for stale in sorted(set(SEMANTIC_ONLY) - seen):
        failures.append(f"{stale}: listed in SEMANTIC_ONLY but fixture file not found")

    for f in failures:
        print(f"FAIL     {f}")
    print(f"valid: {valid_passed} passed, invalid: {invalid_rejected} rejected, "
          f"{semantic_skipped} semantic-skipped, failures: {len(failures)}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
