"""Runs all simulated devices: heartbeat and telemetry schedules, health file."""

from __future__ import annotations

import dataclasses
import logging
import os
import threading
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any

from .config import MANUAL_SCENARIO_LABEL, SimConfig
from .device import ClientFactory, SimulatedDevice, paho_client_factory
from .panel_state import DEVICE_OFFLINE_GRACEFUL, DEVICE_ONLINE, PanelSensor, PanelStore
from .payloads import SchemaValidator
from .script import ScriptPlayer

log = logging.getLogger(__name__)

# Manual mode: the main loop wakes at least this often (panel change => publish <= 1 s, US-032-AC4).
MANUAL_POLL_SECONDS = 1.0
# Manual mode: PUBACK wait for the graceful offline status, so the main loop is not blocked for 2 s (REV F04).
MANUAL_OFFLINE_PUBACK_SECONDS = 0.5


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
        store: PanelStore | None = None,
    ) -> None:
        self.config = config
        self.validator = validator or SchemaValidator(config.schema_dir)
        self._monotonic = monotonic
        self.player: ScriptPlayer | None = None
        # Manual mode (FEAT-014): panel-driven sensors; script and random walk are ignored.
        self.store: PanelStore | None = None
        self._published_sig: dict[str, tuple[Any, ...]] = {}
        self._applied_device: dict[str, str] = {}
        self._force_publish: set[str] = set()
        if config.manual:
            self.store = store or PanelStore(
                config.devices, telemetry_seconds=config.telemetry_seconds, monotonic=monotonic
            )
            device_config = dataclasses.replace(config, scenario=MANUAL_SCENARIO_LABEL)
            panel = self.store

            def readout(room: str) -> Callable[[dict[str, Any]], None]:
                return lambda payload: panel.record_published(room, payload)

            def indicator_readout(room: str) -> Callable[[str], None]:
                return lambda mode: panel.record_indicator(room, mode)

            def accepts_commands(room: str) -> Callable[[], bool]:
                # Panel "Offline" takes effect for commands at once, before the main loop applies it.
                return lambda: panel.requested_device(room) == DEVICE_ONLINE

            self.devices = [
                SimulatedDevice(
                    d,
                    device_config,
                    self.validator,
                    client_factory,
                    sensors=PanelSensor(d.room_id, panel),
                    on_telemetry=readout(d.room_id),
                    on_indicator=indicator_readout(d.room_id),
                    accept_commands=accepts_commands(d.room_id),
                )
                for d in config.devices
            ]
            self._applied_device = {d.room_id: DEVICE_ONLINE for d in config.devices}
        else:
            self.devices = [SimulatedDevice(d, config, self.validator, client_factory) for d in config.devices]
        if config.script is not None and not config.manual:
            # A script disables random occupancy for all devices (ARCH-DEC-ITER02-17).
            for device in self.devices:
                if "occupancy" in device.device.capabilities:
                    device.sensors.force(device.device.initial_occupancy)
            self.player = ScriptPlayer(config.script, {d.device_id: d for d in self.devices})
        self._next_heartbeat: float | None = None
        self._next_telemetry: float | None = None

    def start(self) -> None:
        log.info(
            "simulator starting mode=%s scenario=%s seed=%s devices=%s heartbeat=%ss telemetry=%ss scripted=%s",
            self.config.mode,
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
        if self.store is not None:
            self.manual_round()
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
        if self.store is not None:
            wake = min(wake, now + MANUAL_POLL_SECONDS)
        return wake

    # ---- manual mode (FEAT-014) ------------------------------------------------------------------
    def manual_round(self) -> int:
        """Apply panel device-state requests, then publish telemetry for every room whose panel
        state changed (incl. camera timeout => ``unknown``). Main loop only. Returns publishes."""
        store = self.store
        if store is None:
            return 0
        published = 0
        for device in self.devices:
            room = device.device.room_id
            try:
                self._apply_device_state(device, store.requested_device(room))
                if self._applied_device.get(room, DEVICE_ONLINE) != DEVICE_ONLINE:
                    continue
                sig = store.signature(room)
                due = sig != self._published_sig.get(room) or room in self._force_publish
                if due and device.telemetry():
                    self._published_sig[room] = sig
                    self._force_publish.discard(room)
                    published += 1
            except Exception:  # one room's problem must not stop the others or the heartbeats
                log.exception("manual round failed for device=%s", device.device_id)
        return published

    def _apply_device_state(self, device: SimulatedDevice, requested: str) -> None:
        room = device.device.room_id
        applied = self._applied_device.get(room, DEVICE_ONLINE)
        if requested == applied:
            return
        if applied != DEVICE_ONLINE:
            device.go_online(reboot=False)  # same bootId, seq continues (ARCH-DEC-ITER03-3)
            self._force_publish.add(room)  # retried each tick until the reconnect succeeds
        if requested != DEVICE_ONLINE:
            mode = "graceful" if requested == DEVICE_OFFLINE_GRACEFUL else "silent"
            device.go_offline(mode, timeout=MANUAL_OFFLINE_PUBACK_SECONDS)
        self._applied_device[room] = requested
        log.info("panel device state device=%s %s -> %s", device.device_id, applied, requested)

    def run(self, stop: threading.Event) -> None:
        """Main loop until ``stop`` is set; then graceful shutdown of every device."""
        self.start()
        try:
            while not stop.is_set():
                wake = self.tick(self._monotonic())
                timeout = max(0.0, wake - self._monotonic())
                if self.store is not None:
                    # Panel threads set ``changed``; wake early so a change publishes within <= 1 s.
                    if self.store.changed.wait(timeout):
                        self.store.changed.clear()
                else:
                    stop.wait(timeout)
        finally:
            self.shutdown()

    def shutdown(self) -> None:
        log.info("simulator shutting down: publishing offline status")
        for device in self.devices:
            try:
                device.stop()
            except Exception:
                log.exception("error stopping device=%s", device.device_id)
