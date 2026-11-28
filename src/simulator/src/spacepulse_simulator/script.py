"""Scenario script player (US-007-AC3/AC4, ARCH-DEC-ITER02-17).

Steps run at ``T0 + cycle * durationSeconds + at`` on the monotonic clock, where T0 is the moment
all devices were first connected. Steps are pre-sorted by ``(at, file order)``, so repeated runs
execute the same steps in the same order. ``repeat: true`` restarts the offsets after
``durationSeconds`` **without** reconnecting or rebooting any device (``bootId`` unchanged);
``repeat: false`` holds the last scripted state after the final step.
"""

from __future__ import annotations

import logging
from collections.abc import Mapping
from dataclasses import dataclass
from typing import Protocol

from .config import ACTION_OCCUPANCY, ACTION_OFFLINE, Script, ScriptStep

log = logging.getLogger(__name__)


class ScriptTarget(Protocol):
    """The part of :class:`~spacepulse_simulator.device.SimulatedDevice` a step drives."""

    def set_occupancy(self, state: str) -> bool: ...
    def go_offline(self, mode: str = "graceful", timeout: float = 2.0) -> None: ...
    def go_online(self, *, reboot: bool = False) -> None: ...


@dataclass(frozen=True)
class ExecutedStep:
    cycle: int
    step: ScriptStep
    due: float  # scheduled monotonic time
    executed_at: float  # monotonic time the step ran


class ScriptPlayer:
    def __init__(self, script: Script, targets: Mapping[str, ScriptTarget]) -> None:
        missing = {s.device_id for s in script.steps} - set(targets)
        if missing:
            raise ValueError(f"script references unknown devices: {sorted(missing)}")
        self.script = script
        self._targets = targets
        self.t0: float | None = None
        self.cycle = 0
        self._index = 0
        self.finished = False
        self.executed: list[ExecutedStep] = []

    @property
    def started(self) -> bool:
        return self.t0 is not None

    def start(self, t0: float) -> None:
        if self.t0 is None:
            self.t0 = t0
            log.info(
                "scenario script started T0 duration=%gs repeat=%s steps=%s",
                self.script.duration_seconds,
                self.script.repeat,
                len(self.script.steps),
            )

    def next_due(self) -> float | None:
        """Monotonic time of the next step, or ``None`` if not started / finished."""
        if self.t0 is None or self.finished:
            return None
        step = self.script.steps[self._index]
        return self.t0 + self.cycle * self.script.duration_seconds + step.at

    def tick(self, now: float) -> list[ExecutedStep]:
        """Execute every step due at or before ``now`` (in script order)."""
        done: list[ExecutedStep] = []
        while (due := self.next_due()) is not None and due <= now:
            step = self.script.steps[self._index]
            self._execute(step, now)
            record = ExecutedStep(self.cycle, step, due, now)
            self.executed.append(record)
            done.append(record)
            self._advance()
        return done

    def _advance(self) -> None:
        self._index += 1
        if self._index < len(self.script.steps):
            return
        if self.script.repeat:
            self._index = 0
            self.cycle += 1
            log.info("scenario script cycle %s (offsets restart; bootIds unchanged)", self.cycle)
        else:
            self.finished = True
            log.info("scenario script finished; holding last scripted state")

    def _execute(self, step: ScriptStep, now: float) -> None:
        assert self.t0 is not None
        detail = (
            f" state={step.state}" if step.state else (f" mode={step.mode}" if step.action == ACTION_OFFLINE else "")
        )
        if step.reboot:
            detail += " reboot=true"
        log.info(
            "scenario step t=+%.1fs room=%s action=%s%s cycle=%s elapsed=+%.1fs",
            step.at,
            step.room_id,
            step.action,
            detail,
            self.cycle,
            now - self.t0,
        )
        target = self._targets[step.device_id]
        if step.action == ACTION_OCCUPANCY:
            assert step.state is not None
            target.set_occupancy(step.state)
        elif step.action == ACTION_OFFLINE:
            target.go_offline(step.mode)
        else:
            target.go_online(reboot=step.reboot)
