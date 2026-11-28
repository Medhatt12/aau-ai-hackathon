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

log = logging.getLogger(__name__)


def touch(path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.touch(exist_ok=True)
    now = time.time()
    os.utime(path, (now, now))


class Runner:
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

    def start(self) -> None:
        log.info(
            "simulator starting scenario=%s seed=%s devices=%s heartbeat=%ss telemetry=%ss",
            self.config.scenario, self.config.seed, len(self.devices),
            self.config.heartbeat_seconds, self.config.telemetry_seconds,
        )
        for device in self.devices:
            device.start()

    def heartbeat_round(self) -> bool:
        """Heartbeat every device; touch the health file only if all publishes succeeded."""
        results = [device.heartbeat() for device in self.devices]
        ok = bool(results) and all(results)
        if ok:
            touch(self.config.health_file)
        else:
            log.warning("heartbeat round incomplete: %s/%s devices published", sum(results), len(results))
        return ok

    def telemetry_round(self) -> int:
        return sum(1 for device in self.devices if device.telemetry())

    def run(self, stop: threading.Event) -> None:
        """Main loop until ``stop`` is set; then graceful shutdown of every device."""
        self.start()
        try:
            now = self._monotonic()
            next_heartbeat = now + self.config.heartbeat_seconds
            next_telemetry = now + 1.0  # first telemetry shortly after connect
            while not stop.is_set():
                now = self._monotonic()
                if now >= next_telemetry:
                    self.telemetry_round()
                    next_telemetry = max(next_telemetry + self.config.telemetry_seconds, now)
                if now >= next_heartbeat:
                    self.heartbeat_round()
                    next_heartbeat = max(next_heartbeat + self.config.heartbeat_seconds, now)
                stop.wait(max(0.0, min(next_heartbeat, next_telemetry) - self._monotonic()))
        finally:
            self.shutdown()

    def shutdown(self) -> None:
        log.info("simulator shutting down: publishing offline status")
        for device in self.devices:
            try:
                device.stop()
            except Exception:  # noqa: BLE001 - keep stopping the remaining devices
                log.exception("error stopping device=%s", device.device_id)
