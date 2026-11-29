"""Simulated Eco/Comfort indicator (FEAT-007, ``mqtt:command@v1`` §5 device obligations).

Pure decision logic, no MQTT and no I/O: :class:`SimulatedIndicator` turns a raw ``cmd`` payload into
the ack to publish (or ``None`` = drop). The only "actuation" is the in-memory :attr:`mode` (BR-025).
Not thread-safe by itself: :class:`~spacepulse_simulator.device.SimulatedDevice` calls it under its
publish lock (ARCH-DEC-ITER04-13).

Order of checks for one received command:

1. size > 1024 B, not JSON, or schema-invalid without a UUID ``commandId`` -> drop + :attr:`dropped`
2. schema-invalid with a UUID ``commandId`` -> ``rejected``/``invalid_command`` (not stored)
3. ``commandId`` in the dedup buffer -> stored ack again, ``duplicate: true``, attempt of this copy
4. ``deviceId`` != own -> ``rejected``/``wrong_device``
5. ``expiresAt <= issuedAt`` -> ``rejected``/``invalid_command``
6. ``now > expiresAt`` (clock synced) -> ``expired``/``expired``, not executed
7. execute: ``mode = params.mode`` -> ``completed`` with the resulting ``indicatorMode``

Results of steps 4-7 are stored in a ring buffer of the last 16 ``commandId``s.
"""

from __future__ import annotations

import json
import re
from collections import OrderedDict
from collections.abc import Callable
from dataclasses import dataclass
from datetime import UTC, datetime
from typing import Any

from .payloads import COMMAND, SchemaValidator

INDICATOR_MODES = ("eco", "comfort")
BOOT_MODE = "comfort"  # fail-safe boot default (mqtt:command@v1 §5.5)
DEDUP_SIZE = 16
MAX_COMMAND_BYTES = 1024

COMPLETED = "completed"
REJECTED = "rejected"
EXPIRED = "expired"
INVALID_COMMAND = "invalid_command"
WRONG_DEVICE = "wrong_device"

_UUID = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")
_UTC_TIME = re.compile(r"^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(?:\.(\d{1,9}))?Z$")


def parse_utc(value: str) -> datetime:
    """Contract ``utcTime`` (``Z`` suffix, up to 9 fraction digits) -> aware UTC datetime (µs precision)."""
    match = _UTC_TIME.match(value)
    if match is None:
        raise ValueError("not a contract utcTime")
    base = datetime.strptime(match.group(1), "%Y-%m-%dT%H:%M:%S").replace(tzinfo=UTC)
    fraction = (match.group(2) or "")[:6].ljust(6, "0")
    return base.replace(microsecond=int(fraction))


@dataclass(frozen=True)
class AckDecision:
    """What to publish on ``.../ack`` for one received command copy."""

    command_id: str
    attempt: int
    result: str
    indicator_mode: str
    reason: str | None = None
    duplicate: bool = False
    executed: bool = False


@dataclass(frozen=True)
class _StoredAck:
    result: str
    reason: str | None
    indicator_mode: str


class SimulatedIndicator:
    """In-memory Eco/Comfort indicator of one simulated device."""

    def __init__(self, device_id: str, validator: SchemaValidator, clock: Callable[[], datetime]) -> None:
        self.device_id = device_id
        self._validator = validator
        self._clock = clock
        self.mode = BOOT_MODE
        self.dropped = 0  # local counter for undecodable / unattributable commands
        self._handled: OrderedDict[str, _StoredAck] = OrderedDict()

    def reset(self) -> None:
        """Simulated reboot: boot default ``comfort`` and an empty dedup buffer."""
        self.mode = BOOT_MODE
        self._handled.clear()

    def known_command_ids(self) -> tuple[str, ...]:
        return tuple(self._handled)

    def handle(self, raw: bytes) -> AckDecision | None:
        """Decide the ack for one received ``cmd`` payload; ``None`` means drop silently (counted)."""
        if len(raw) > MAX_COMMAND_BYTES:
            self._drop()
            return None
        try:
            command: Any = json.loads(raw.decode("utf-8"))
        except (UnicodeDecodeError, ValueError, RecursionError):
            self._drop()  # C-05: non-JSON body
            return None
        if self._validator.errors(COMMAND, command):
            return self._reject_invalid_schema(command)
        command_id: str = command["commandId"]
        attempt: int = command["attempt"]
        stored = self._handled.get(command_id)
        if stored is not None:  # S6: no re-execution, same result, new messageId/seq
            return AckDecision(command_id, attempt, stored.result, stored.indicator_mode, stored.reason, duplicate=True)
        if command["deviceId"] != self.device_id:
            return self._final(command_id, attempt, REJECTED, WRONG_DEVICE)
        try:
            issued_at = parse_utc(command["issuedAt"])
            expires_at = parse_utc(command["expiresAt"])
        except ValueError:
            return self._final(command_id, attempt, REJECTED, INVALID_COMMAND)
        if expires_at <= issued_at:
            return self._final(command_id, attempt, REJECTED, INVALID_COMMAND)
        if self._clock().astimezone(UTC) > expires_at:  # simulator clock is always synced
            return self._final(command_id, attempt, EXPIRED, EXPIRED)
        self.mode = command["params"]["mode"]  # the only actuation: in-memory indicator (BR-025)
        return self._final(command_id, attempt, COMPLETED, None, executed=True)

    # ---- helpers ---------------------------------------------------------------------------------
    def _drop(self) -> None:
        self.dropped += 1

    def _reject_invalid_schema(self, command: Any) -> AckDecision | None:
        command_id = command.get("commandId") if isinstance(command, dict) else None
        if not isinstance(command_id, str) or not _UUID.match(command_id):
            self._drop()
            return None
        attempt = command.get("attempt")
        if isinstance(attempt, bool) or not isinstance(attempt, int) or not 1 <= attempt <= 3:
            attempt = 1
        return AckDecision(command_id, attempt, REJECTED, self.mode, INVALID_COMMAND)

    def _final(
        self, command_id: str, attempt: int, result: str, reason: str | None, *, executed: bool = False
    ) -> AckDecision:
        self._handled[command_id] = _StoredAck(result, reason, self.mode)
        while len(self._handled) > DEDUP_SIZE:
            self._handled.popitem(last=False)  # evict the oldest commandId
        return AckDecision(command_id, attempt, result, self.mode, reason, executed=executed)
