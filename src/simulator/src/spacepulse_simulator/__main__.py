"""Entry point: ``spacepulse-sim`` / ``python -m spacepulse_simulator``."""

from __future__ import annotations

import logging
import os
import signal
import sys
import threading
from types import FrameType

from .config import ConfigError, load_config
from .runner import Runner

log = logging.getLogger("spacepulse_simulator")


def main() -> int:
    logging.basicConfig(
        level=os.environ.get("SIM_LOG_LEVEL", "INFO").upper(),
        format="%(asctime)s %(levelname)s %(name)s %(message)s",
    )
    panel_bind: str | None = None
    try:
        config = load_config()
        if config.manual:
            from .panel import panel_bind_from_env

            panel_bind = panel_bind_from_env(os.environ)  # fail closed on an unexpected bind address
    except ConfigError as exc:
        log.error("configuration error: %s", exc)
        return 2

    stop = threading.Event()

    def _handle(signum: int, _frame: FrameType | None) -> None:
        log.info("signal %s received, stopping", signum)
        stop.set()

    signal.signal(signal.SIGINT, _handle)
    signal.signal(signal.SIGTERM, _handle)

    runner = Runner(config)
    panel = None
    if runner.store is not None and panel_bind is not None:
        # Manual mode (FEAT-014): panel only; scenario mode never starts it (ARCH-DEC-ITER03-1).
        from .panel import start_panel

        panel = start_panel(runner.store, os.environ.get("CAMERA_BRIDGE_TOKEN") or None, host=panel_bind)
    try:
        runner.run(stop)
    finally:
        if panel is not None:
            panel.stop()
    return 0


if __name__ == "__main__":
    sys.exit(main())
