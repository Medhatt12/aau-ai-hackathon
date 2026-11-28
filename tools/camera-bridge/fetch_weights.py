"""Download the SIMULATED demo camera model weights once and verify their SHA-256 (SR-CAM-06).

    python tools/camera-bridge/fetch_weights.py

Source: the official Ultralytics GitHub release asset (``WEIGHTS_URL``). The file is written to
``tools/camera-bridge/weights/yolov8n.pt`` (git-ignored) only if the hash matches ``WEIGHTS_SHA256``.
The bridge itself never downloads anything at runtime.
"""

from __future__ import annotations

import hashlib
import sys
import urllib.request

from bridge_core import WEIGHTS_PATH, WEIGHTS_SHA256, WEIGHTS_URL, sha256_file

MAX_BYTES = 50 * 1024 * 1024
TIMEOUT_SECONDS = 120


def main() -> int:
    if WEIGHTS_PATH.is_file() and sha256_file(WEIGHTS_PATH) == WEIGHTS_SHA256:
        print(f"OK: {WEIGHTS_PATH} already present, SHA-256 verified")
        return 0
    WEIGHTS_PATH.parent.mkdir(parents=True, exist_ok=True)
    partial = WEIGHTS_PATH.with_name(WEIGHTS_PATH.name + ".partial")
    digest = hashlib.sha256()
    size = 0
    print(f"Downloading {WEIGHTS_URL}")
    with urllib.request.urlopen(WEIGHTS_URL, timeout=TIMEOUT_SECONDS) as response, partial.open("wb") as out:
        while chunk := response.read(1 << 20):
            size += len(chunk)
            if size > MAX_BYTES:
                out.close()
                partial.unlink(missing_ok=True)
                print("ERROR: download larger than expected; aborted", file=sys.stderr)
                return 1
            digest.update(chunk)
            out.write(chunk)
    actual = digest.hexdigest()
    if actual != WEIGHTS_SHA256:
        partial.unlink(missing_ok=True)
        print(f"ERROR: SHA-256 mismatch (got {actual}); file discarded", file=sys.stderr)
        return 1
    partial.replace(WEIGHTS_PATH)
    print(f"OK: {WEIGHTS_PATH} ({size} bytes), SHA-256 {actual}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
