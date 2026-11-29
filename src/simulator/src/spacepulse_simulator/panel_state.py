"""In-memory control-panel state (FEAT-014 manual mode) and the sensor that reads it.

HTTP threads only *mutate* :class:`PanelStore` (under one lock); the simulator main loop is the
only publisher (ARCH-DEC-ITER03-2). Every mutation sets :attr:`PanelStore.changed` so the main
loop publishes within <= 1 s (US-032-AC4).
"""

from __future__ import annotations

import math
import threading
import time
from collections.abc import Callable, Iterable
from dataclasses import dataclass
from datetime import UTC, datetime
from typing import Any

from .config import DeviceConfig
from .indicator import BOOT_MODE as INDICATOR_BOOT_MODE
from .indicator import INDICATOR_MODES
from .payloads import utc_now_iso
from .sensors import SOUND_WINDOW_MIN_SEC

SOURCE_MANUAL = "manual"
SOURCE_CAMERA = "camera"
SOURCES = (SOURCE_MANUAL, SOURCE_CAMERA)
OCCUPANCY_VALUES = ("occupied", "vacant", "unknown")
CAMERA_STATES = ("occupied", "vacant")
DEVICE_ONLINE = "online"
DEVICE_OFFLINE_GRACEFUL = "offline_graceful"
DEVICE_OFFLINE_SILENT = "offline_silent"
DEVICE_STATES = (DEVICE_ONLINE, DEVICE_OFFLINE_GRACEFUL, DEVICE_OFFLINE_SILENT)
NOISE_MIN_DBA = 20.0  # mqtt:telemetry@v1 sound.levelDbA range
NOISE_MAX_DBA = 130.0
# PO-DEC-ITER03-5 defaults.
DEFAULT_OCCUPANCY = "vacant"
DEFAULT_NOISE_DBA = 35.0
MANUAL_CONFIDENCE = 0.95
# SR-CAM-03: Camera room publishes ``unknown`` until the first valid POST and after > 15 s silence.
CAMERA_TIMEOUT_SECONDS = 15.0


@dataclass
class _Room:
    room_id: str
    device_id: str
    has_sound: bool
    source: str = SOURCE_MANUAL
    occupancy: str = DEFAULT_OCCUPANCY
    noise_enabled: bool = True
    noise_dba: float = DEFAULT_NOISE_DBA
    device: str = DEVICE_ONLINE
    camera_state: str | None = None
    camera_confidence: float | None = None
    camera_at: float | None = None  # monotonic receive time
    camera_at_utc: str | None = None
    revision: int = 0
    last: dict[str, Any] | None = None
    indicator: str = INDICATOR_BOOT_MODE  # simulated Eco/Comfort indicator shown by the device (FEAT-007)


class PanelStore:
    """Thread-safe per-room panel state. Only rooms of the configured devices exist (Atlas has none)."""

    def __init__(
        self,
        devices: Iterable[DeviceConfig],
        *,
        telemetry_seconds: int = 5,
        monotonic: Callable[[], float] = time.monotonic,
        wall: Callable[[], datetime] | None = None,
    ) -> None:
        self._lock = threading.Lock()
        self.changed = threading.Event()
        self._monotonic = monotonic
        self._wall = wall or (lambda: datetime.now(UTC))
        self._window = max(SOUND_WINDOW_MIN_SEC, telemetry_seconds)
        self._rooms: dict[str, _Room] = {}
        for dev in devices:
            if "occupancy" not in dev.capabilities:
                raise ValueError(f"{dev.device_id}: manual mode needs the occupancy capability")
            self._rooms[dev.room_id] = _Room(dev.room_id, dev.device_id, "sound" in dev.capabilities)

    # ---- queries -------------------------------------------------------------------------------
    def room_ids(self) -> tuple[str, ...]:
        return tuple(self._rooms)

    def has_room(self, room_id: str) -> bool:
        return room_id in self._rooms

    def requested_device(self, room_id: str) -> str:
        with self._lock:
            return self._rooms[room_id].device

    def source(self, room_id: str) -> str:
        with self._lock:
            return self._rooms[room_id].source

    def _effective(self, room: _Room, now: float) -> tuple[str, float]:
        if room.source == SOURCE_MANUAL:
            state = room.occupancy
            return state, (0.0 if state == "unknown" else MANUAL_CONFIDENCE)
        fresh = room.camera_at is not None and (now - room.camera_at) <= CAMERA_TIMEOUT_SECONDS
        if fresh and room.camera_state is not None and room.camera_confidence is not None:
            return room.camera_state, room.camera_confidence
        return "unknown", 0.0  # fail-safe: camera silence never yields "vacant" (TM-61)

    def effective(self, room_id: str) -> tuple[str, float]:
        with self._lock:
            return self._effective(self._rooms[room_id], self._monotonic())

    def signature(self, room_id: str) -> tuple[Any, ...]:
        """Changes whenever the published body must change (panel edit, camera state, timeout)."""
        with self._lock:
            room = self._rooms[room_id]
            state, _ = self._effective(room, self._monotonic())
            return (room.revision, state, room.source, room.noise_enabled, room.noise_dba)

    def telemetry_body(self, room_id: str) -> dict[str, Any]:
        """Contract-only body: ``occupancy`` always, ``sound`` only when noise is on; no ``item``."""
        with self._lock:
            room = self._rooms[room_id]
            state, confidence = self._effective(room, self._monotonic())
            body: dict[str, Any] = {"occupancy": {"state": state, "confidence": confidence}}
            if room.noise_enabled and room.has_sound:
                body["sound"] = {"levelDbA": room.noise_dba, "windowSec": self._window, "calibrated": False}
            return body

    def snapshot(self) -> list[dict[str, Any]]:
        """Explicit DTOs for ``GET /api/rooms`` (no credentials, no token; SR-PNL-06)."""
        now = self._monotonic()
        with self._lock:
            out: list[dict[str, Any]] = []
            for room in self._rooms.values():
                state, confidence = self._effective(room, now)
                camera = None
                if room.camera_at is not None:
                    camera = {
                        "state": room.camera_state,
                        "confidence": room.camera_confidence,
                        "receivedAt": room.camera_at_utc,
                        "ageSeconds": round(max(0.0, now - room.camera_at), 1),
                    }
                out.append(
                    {
                        "roomId": room.room_id,
                        "deviceId": room.device_id,
                        "source": room.source,
                        "occupancy": room.occupancy,
                        "noiseEnabled": room.noise_enabled,
                        "noiseDbA": room.noise_dba,
                        "device": room.device,
                        "effectiveState": state,
                        "effectiveConfidence": confidence,
                        "camera": camera,
                        "last": dict(room.last) if room.last is not None else None,
                        "indicator": room.indicator,
                    }
                )
            return out

    def room_snapshot(self, room_id: str) -> dict[str, Any]:
        return next(r for r in self.snapshot() if r["roomId"] == room_id)

    # ---- mutations (HTTP threads) ----------------------------------------------------------------
    def update(self, room_id: str, changes: dict[str, Any]) -> None:
        """Apply an already validated partial update (keys as in ``POST /api/rooms/{roomId}``)."""
        with self._lock:
            room = self._rooms[room_id]
            if "source" in changes and changes["source"] != room.source:
                room.source = changes["source"]
                # Fresh start on every switch: Camera begins "unknown" until the first valid POST.
                room.camera_state = room.camera_confidence = room.camera_at = room.camera_at_utc = None
            if "occupancy" in changes:
                room.occupancy = changes["occupancy"]
            if "noiseEnabled" in changes:
                room.noise_enabled = changes["noiseEnabled"]
            if "noiseDbA" in changes:
                room.noise_dba = changes["noiseDbA"]
            if "device" in changes:
                room.device = changes["device"]
            room.revision += 1
        self.changed.set()

    def camera_signal(self, room_id: str, state: str, confidence: float) -> bool:
        """Store a valid, authenticated camera signal. False (nothing stored) if not in Camera mode."""
        if state not in CAMERA_STATES or not (0.0 <= confidence <= 1.0) or math.isnan(confidence):
            raise ValueError("invalid camera signal")
        with self._lock:
            room = self._rooms[room_id]
            if room.source != SOURCE_CAMERA:
                return False
            room.camera_state = state
            room.camera_confidence = confidence
            room.camera_at = self._monotonic()
            room.camera_at_utc = utc_now_iso(self._wall())
        self.changed.set()
        return True

    def record_indicator(self, room_id: str, mode: str) -> None:
        """Readout of the device's simulated indicator (paho thread). Not a panel edit: no publish."""
        if mode not in INDICATOR_MODES:
            raise ValueError(f"invalid indicator mode {mode!r}")
        with self._lock:
            room = self._rooms.get(room_id)
            if room is not None:
                room.indicator = mode

    def record_published(self, room_id: str, payload: dict[str, Any]) -> None:
        """Readout of the last telemetry handed to the broker client (US-032-AC8)."""
        occupancy = payload.get("occupancy") or {}
        sound = payload.get("sound")
        with self._lock:
            room = self._rooms.get(room_id)
            if room is None:
                return
            room.last = {
                "state": occupancy.get("state"),
                "confidence": occupancy.get("confidence"),
                "levelDbA": sound.get("levelDbA") if isinstance(sound, dict) else None,
                "seq": payload.get("seq"),
                "publishedAt": payload.get("deviceTime"),
            }


class PanelSensor:
    """Sensor for one device in manual mode: the telemetry body comes from the panel state."""

    def __init__(self, room_id: str, store: PanelStore) -> None:
        self.room_id = room_id
        self.store = store

    def force(self, state: str) -> None:
        if state not in OCCUPANCY_VALUES:
            raise ValueError(f"invalid occupancy state {state!r}")
        self.store.update(self.room_id, {"occupancy": state})

    def step(self) -> dict[str, Any]:
        return self.store.telemetry_body(self.room_id)
