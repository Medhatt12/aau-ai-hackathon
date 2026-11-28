"""Runs all simulated devices: heartbeat and telemetry schedules, health file."""

from __future__ import annotations

import logging
import os
import threading
import time
from collections.abc import Callable
from pathlib import Path

from .config import SimConfig
from .device import ClientFactory, SimulatedDevice, paho_client_factory
from .payloads import SchemaValidator
from .script import ScriptPlayer

log = logging.getLogger(__name__)


def touch(path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.touch(exist_ok=True)
    now = time.time()
    os.utime(path, (now, now))


class Runner:
    # While waiting for T0 (all devices connected) the loop polls at this period.
    T0_POLL_SECONDS = 0.1

    def __init__(
        self,
        config: SimConfig,
        client_factory: ClientFactory = paho_client_factory,
        validator: SchemaValidator | None = None,
        monotonic: Callable[[], float] = time.monotonic,
    ) -> None:
        self.config = config
        self.validator = validator or SchemaValidator(config.schema_dir)
        self.devices = [SimulatedDevice(d, config, self.validator, client_factory) for d in config.devices]
        self._monotonic = monotonic
        self.player: ScriptPlayer | None = None
        if config.script is not None:
            # A script disables random occupancy for all devices (ARCH-DEC-ITER02-17).
            for device in self.devices:
                if "occupancy" in device.device.capabilities:
                    device.sensors.force(device.device.initial_occupancy)
            self.player = ScriptPlayer(config.script, {d.device_id: d for d in self.devices})
        self._next_heartbeat: float | None = None
        self._next_telemetry: float | None = None

    def start(self) -> None:
        log.info(
            "simulator starting scenario=%s seed=%s devices=%s heartbeat=%ss telemetry=%ss scripted=%s",
            self.config.scenario,
            self.config.seed,
            len(self.devices),
            self.config.heartbeat_seconds,
            self.config.telemetry_seconds,
            self.player is not None,
        )
        for device in self.devices:
            device.start()

    def heartbeat_round(self) -> bool:
        """Heartbeat every device; touch the health file only if all publishes succeeded.

        Devices intentionally offline by the scenario script are excluded (design §8 health rule).
        """
        active = [device for device in self.devices if not device.script_offline]
        results = [device.heartbeat() for device in active]
        ok = all(results)
        if ok:
            touch(self.config.health_file)
        else:
            log.warning("heartbeat round incomplete: %s/%s devices published", sum(results), len(results))
        return ok

    def telemetry_round(self) -> int:
        return sum(1 for device in self.devices if device.telemetry())

    def tick(self, now: float) -> float:
        """One scheduler iteration at monotonic ``now``; returns the next wake-up time.

        Order per tick: scenario steps due, then telemetry, then heartbeat. Deterministic for a
        given sequence of ``now`` values (tests drive it with a fake clock).
        """
        if self._next_heartbeat is None or self._next_telemetry is None:
            self._next_heartbeat = now + self.config.heartbeat_seconds
            self._next_telemetry = now + 1.0  # first telemetry shortly after connect
        player = self.player
        if player is not None:
            if not player.started and all(d.connected.is_set() for d in self.devices):
                player.start(now)
            player.tick(now)
        if now >= self._next_telemetry:
            self.telemetry_round()
            self._next_telemetry = max(self._next_telemetry + self.config.telemetry_seconds, now)
        if now >= self._next_heartbeat:
            self.heartbeat_round()
            self._next_heartbeat = max(self._next_heartbeat + self.config.heartbeat_seconds, now)
        wake = min(self._next_heartbeat, self._next_telemetry)
        if player is not None:
            due = player.next_due()
            if not player.started:
                wake = min(wake, now + self.T0_POLL_SECONDS)
            elif due is not None:
                wake = min(wake, due)
        return wake

    def run(self, stop: threading.Event) -> None:
        """Main loop until ``stop`` is set; then graceful shutdown of every device."""
        self.start()
        try:
            while not stop.is_set():
                wake = self.tick(self._monotonic())
                stop.wait(max(0.0, wake - self._monotonic()))
        finally:
            self.shutdown()

    def shutdown(self) -> None:
        log.info("simulator shutting down: publishing offline status")
        for device in self.devices:
            try:
                device.stop()
            except Exception:
                log.exception("error stopping device=%s", device.device_id)
