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
    try:
        config = load_config()
    except ConfigError as exc:
        log.error("configuration error: %s", exc)
        return 2

    stop = threading.Event()

    def _handle(signum: int, _frame: FrameType | None) -> None:
        log.info("signal %s received, stopping", signum)
        stop.set()

    signal.signal(signal.SIGINT, _handle)
    signal.signal(signal.SIGTERM, _handle)

    Runner(config).run(stop)
    return 0


if __name__ == "__main__":
    sys.exit(main())
