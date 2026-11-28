"""Container health check: exit 0 if the heartbeat file was touched < 30 s ago, else 1.

Usage: ``python -m spacepulse_simulator.health`` (path from ``SIM_HEALTH_FILE``).
"""

from __future__ import annotations

import os
import sys
import time
from pathlib import Path

from .config import DEFAULT_HEALTH_FILE

MAX_AGE_SECONDS = 30.0


def is_healthy(path: Path, max_age: float = MAX_AGE_SECONDS, now: float | None = None) -> bool:
    try:
        mtime = path.stat().st_mtime
    except OSError:
        return False
    current = time.time() if now is None else now
    return (current - mtime) < max_age


def main() -> int:
    path = Path(os.environ.get("SIM_HEALTH_FILE", "") or DEFAULT_HEALTH_FILE)
    healthy = is_healthy(path)
    print(f"{'healthy' if healthy else 'unhealthy'}: {path}")
    return 0 if healthy else 1


if __name__ == "__main__":
    sys.exit(main())
