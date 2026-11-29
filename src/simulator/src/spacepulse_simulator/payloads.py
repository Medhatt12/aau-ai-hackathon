"""Contract payloads: topics, envelope/seq handling and schema validation.

Mirrors ``mqtt:status@v1`` and ``mqtt:telemetry@v1`` (docs/architecture/contracts).
"""

from __future__ import annotations

import json
import threading
import time
import uuid
from collections.abc import Callable
from dataclasses import dataclass
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from jsonschema import Draft202012Validator

SCHEMA_VERSION = "1.0"
STATUS = "status"
TELEMETRY = "telemetry"
ACK = "ack"
COMMAND = "command"
SCHEMA_FILES = {
    STATUS: "mqtt-status-v1.schema.json",
    TELEMETRY: "mqtt-telemetry-v1.schema.json",
    ACK: "mqtt-ack-v1.schema.json",
    COMMAND: "mqtt-command-v1.schema.json",
}
# Topic suffix per message kind (mqtt:command@v1 §1: the command topic ends in ``/cmd``).
TOPIC_SUFFIX = {STATUS: "status", TELEMETRY: "telemetry", ACK: "ack", COMMAND: "cmd"}
QOS = 1
MAX_PAYLOAD_BYTES = 2048

Payload = dict[str, Any]


def topic(org_id: str, device_id: str, kind: str) -> str:
    """``spacepulse/v1/{orgId}/devices/{deviceId}/{suffix}`` for a message kind (``command`` -> ``cmd``)."""
    if kind not in TOPIC_SUFFIX:
        raise ValueError(f"unknown message kind {kind!r}")
    return f"spacepulse/v1/{org_id}/devices/{device_id}/{TOPIC_SUFFIX[kind]}"


def utc_now_iso(now: datetime | None = None) -> str:
    """UTC timestamp with millisecond precision and ``Z`` suffix (contract ``utcTime``)."""
    value = (now or datetime.now(UTC)).astimezone(UTC)
    return value.strftime("%Y-%m-%dT%H:%M:%S.") + f"{value.microsecond // 1000:03d}Z"


def encode(payload: Payload) -> bytes:
    return json.dumps(payload, separators=(",", ":"), ensure_ascii=False).encode("utf-8")


class SchemaValidator:
    """Validates payloads with the same JSON Schemas used by backend and firmware checks."""

    def __init__(self, schema_dir: Path) -> None:
        self._validators: dict[str, Draft202012Validator] = {}
        for kind, filename in SCHEMA_FILES.items():
            schema = json.loads((schema_dir / filename).read_text(encoding="utf-8"))
            Draft202012Validator.check_schema(schema)
            self._validators[kind] = Draft202012Validator(schema, format_checker=Draft202012Validator.FORMAT_CHECKER)

    def errors(self, kind: str, payload: object) -> list[str]:
        """Return human-readable validation errors (empty list = valid)."""
        validator = self._validators[kind]
        found = [
            f"{'/'.join(str(p) for p in err.absolute_path) or '<root>'}: {err.message}"
            for err in validator.iter_errors(payload)
        ]
        if not found and isinstance(payload, dict) and len(encode(payload)) > MAX_PAYLOAD_BYTES:
            found.append(f"payload exceeds {MAX_PAYLOAD_BYTES} bytes")
        return found

    def is_valid(self, kind: str, payload: object) -> bool:
        return not self.errors(kind, payload)


@dataclass(frozen=True)
class DeviceIdentity:
    device_id: str
    room_id: str
    software_version: str
    capabilities: tuple[str, ...]
    scenario: str
    seed: int


class PayloadFactory:
    """Builds envelopes for one device process lifetime (one ``bootId``).

    ``seq`` is a single counter shared by status and telemetry, strictly increasing per ``bootId``
    and starting at 1. The LWT payload is the only one with ``seq`` = 0.
    """

    def __init__(
        self,
        identity: DeviceIdentity,
        heartbeat_seconds: int,
        telemetry_seconds: int,
        *,
        clock: Callable[[], datetime] | None = None,
        monotonic: Callable[[], float] = time.monotonic,
        boot_id: str | None = None,
    ) -> None:
        self.identity = identity
        self.heartbeat_seconds = heartbeat_seconds
        self.telemetry_seconds = telemetry_seconds
        self.boot_id = boot_id or str(uuid.uuid4())
        self._clock = clock or (lambda: datetime.now(UTC))
        self._monotonic = monotonic
        self._started = monotonic()
        self._seq = 0
        self._lock = threading.Lock()

    @property
    def last_seq(self) -> int:
        return self._seq

    def now(self) -> datetime:
        """Device wall clock (UTC); the same clock stamps ``deviceTime`` and checks command expiry."""
        return self._clock().astimezone(UTC)

    def rebooted(self) -> PayloadFactory:
        """Factory for a simulated device reboot: new ``bootId``, ``seq`` restarts at 1, uptime 0."""
        return PayloadFactory(
            self.identity,
            self.heartbeat_seconds,
            self.telemetry_seconds,
            clock=self._clock,
            monotonic=self._monotonic,
        )

    def _next_seq(self) -> int:
        with self._lock:
            self._seq += 1
            return self._seq

    def _envelope(self, seq: int) -> Payload:
        ident = self.identity
        return {
            "schemaVersion": SCHEMA_VERSION,
            "messageId": str(uuid.uuid4()),
            "deviceId": ident.device_id,
            "roomId": ident.room_id,
            "source": "simulated" if ident.device_id.startswith("sim-") else "physical",
            "softwareVersion": ident.software_version,
            "bootId": self.boot_id,
            "seq": seq,
            "deviceTime": utc_now_iso(self._clock()),
            "timeSynced": True,
        }

    def _sim_label(self) -> dict[str, Any]:
        return {"scenario": self.identity.scenario, "seed": self.identity.seed}

    def online_status(self, reason: str, indicator_mode: str = "comfort") -> Payload:
        """``state: online`` with ``reason`` ``connect`` | ``heartbeat`` | ``change``."""
        if reason not in ("connect", "heartbeat", "change"):
            raise ValueError(f"invalid online reason {reason!r}")
        payload = self._envelope(self._next_seq())
        payload.update(
            {
                "state": "online",
                "reason": reason,
                "capabilities": list(self.identity.capabilities),
                "indicatorMode": indicator_mode,
                "heartbeatIntervalSec": self.heartbeat_seconds,
                "telemetryIntervalSec": self.telemetry_seconds,
                "uptimeSec": max(0, int(self._monotonic() - self._started)),
            }
        )
        if payload["source"] == "simulated":
            payload["sim"] = self._sim_label()
        return payload

    def shutdown_status(self) -> Payload:
        payload = self._envelope(self._next_seq())
        payload.update({"state": "offline", "reason": "shutdown"})
        return payload

    def lwt_status(self) -> Payload:
        """Last Will, composed at connect time: ``seq`` 0, connect-time ``deviceTime``."""
        payload = self._envelope(0)
        payload.update({"state": "offline", "reason": "lwt"})
        return payload

    def ack(
        self,
        command_id: str,
        attempt: int,
        result: str,
        *,
        reason: str | None = None,
        indicator_mode: str | None = None,
        duplicate: bool = False,
    ) -> Payload:
        """``mqtt:ack@v1``: envelope (new ``messageId``/``seq``) + correlation and result.

        The ack schema allows no ``sim`` block; simulated acks are labelled by ``source: simulated``.
        """
        payload = self._envelope(self._next_seq())
        payload.update({"commandId": command_id, "attempt": attempt, "result": result})
        if reason is not None:
            payload["reason"] = reason
        if indicator_mode is not None:
            payload["indicatorMode"] = indicator_mode
        if duplicate:
            payload["duplicate"] = True
        return payload

    def telemetry(self, body: Payload) -> Payload:
        """Telemetry envelope + derived body (``occupancy`` / ``sound`` / ``item``)."""
        allowed = {"occupancy", "sound", "item"}
        if not body or not set(body) <= allowed:
            raise ValueError(f"telemetry body must contain only {sorted(allowed)}")
        payload = self._envelope(self._next_seq())
        payload.update(body)
        return payload
