"""Seeded, derived-only sensor model (no raw audio/video, BR-017/BR-030)."""

from __future__ import annotations

import random
from typing import Any, Protocol

SOUND_WINDOW_MIN_SEC = 10


class Sensor(Protocol):
    """What a :class:`~spacepulse_simulator.device.SimulatedDevice` needs from its signal source."""

    def force(self, state: str) -> None: ...

    def step(self) -> dict[str, Any]: ...


class SensorModel:
    """Per-device random walk of occupancy, sound level and item detection.

    Deterministic for a given ``(seed, device_id)``: the RNG is seeded with ``f"{seed}:{device_id}"``.
    """

    def __init__(
        self,
        device_id: str,
        seed: int,
        capabilities: tuple[str, ...],
        occupied_probability: float,
        telemetry_seconds: int,
    ) -> None:
        self._rng = random.Random(f"{seed}:{device_id}")
        self._caps = frozenset(capabilities)
        self._p_occupied = occupied_probability
        self._window = max(SOUND_WINDOW_MIN_SEC, telemetry_seconds)
        self.occupied = self._rng.random() < occupied_probability
        # Scripted occupancy (``occupied``/``vacant``/``unknown``); ``None`` = seeded random walk.
        self.forced_state: str | None = None

    def force(self, state: str) -> None:
        """Pin occupancy to a scripted state (scenario ``script``; random walk disabled)."""
        if state not in ("occupied", "vacant", "unknown"):
            raise ValueError(f"invalid occupancy state {state!r}")
        self.forced_state = state
        self.occupied = state == "occupied"

    def step(self) -> dict[str, Any]:
        """Advance one telemetry period and return the telemetry body."""
        if self.forced_state is None:
            # Sticky state: ~10 % chance per tick to re-draw occupancy from the room's probability.
            if self._rng.random() < 0.1:
                self.occupied = self._rng.random() < self._p_occupied
            state = "occupied" if self.occupied else "vacant"
        else:
            state = self.forced_state
        body: dict[str, Any] = {}
        if "occupancy" in self._caps:
            confidence = round(self._rng.uniform(0.75, 0.99), 2)
            body["occupancy"] = {
                "state": state,
                # A device reporting ``unknown`` has no classifier result (warm-up/sensor fault).
                "confidence": 0.0 if state == "unknown" else confidence,
            }
        if "sound" in self._caps:
            base = 52.0 if self.occupied else 33.0
            level = min(130.0, max(20.0, base + self._rng.gauss(0.0, 4.0)))
            body["sound"] = {"levelDbA": round(level, 1), "windowSec": self._window, "calibrated": False}
        if "item" in self._caps:
            body["item"] = {
                "potentialItemLeft": False,
                "confidence": round(self._rng.uniform(0.6, 0.95), 2),
            }
        return body
