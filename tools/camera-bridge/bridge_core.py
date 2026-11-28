"""SIMULATED demo camera bridge — pure, camera-free logic (BR-030a, SR-CAM-01…09).

Nothing in this module touches a camera, a model or image data. It holds:

* :class:`Debouncer` — occupied after >= 2 s of continuous person detection, vacant after >= 5 s
  without; no output until the first debounced state (US-035-AC1).
* :func:`build_payload` — the only data that ever leaves the bridge: ``{"state", "confidence"}``.
* :func:`panel_endpoint` — loopback-only panel URL (SR-CAM-05).
* :func:`load_token` — ``CAMERA_BRIDGE_TOKEN`` from the environment or the repo-root ``.env``.
* :class:`PanelClient` — stdlib ``urllib`` POST, proxies disabled, redirects refused.
* :func:`sha256_file` / :func:`verify_weights` — model weights integrity (SR-CAM-06).
"""

from __future__ import annotations

import hashlib
import json
import logging
import math
import os
import urllib.error
import urllib.parse
import urllib.request
from collections.abc import Mapping
from dataclasses import dataclass
from pathlib import Path
from typing import Any

log = logging.getLogger("camera_bridge")

BRIDGE_DIR = Path(__file__).resolve().parent
REPO_ROOT = BRIDGE_DIR.parent.parent
DEFAULT_PANEL_URL = "http://127.0.0.1:8090"
TOKEN_ENV = "CAMERA_BRIDGE_TOKEN"
OCCUPIED_AFTER_SECONDS = 2.0
VACANT_AFTER_SECONDS = 5.0
POST_INTERVAL_SECONDS = 2.0
DETECTION_THRESHOLD = 0.5
STATES = ("occupied", "vacant")
_LOOPBACK_NAMES = frozenset({"127.0.0.1", "localhost"})

# Official Ultralytics release asset (SR-CAM-06). Hash recorded 2026-11-28 from a one-time download.
WEIGHTS_NAME = "yolov8n.pt"
WEIGHTS_URL = "https://github.com/ultralytics/assets/releases/download/v8.3.0/yolov8n.pt"
WEIGHTS_SHA256 = "f59b3d833e2ff32e194b5bb8e08d211dc7c5bdf144b90d2c8412c47ccfc83b36"
WEIGHTS_PATH = BRIDGE_DIR / "weights" / WEIGHTS_NAME


class BridgeError(Exception):
    """Startup/configuration problem; the message never contains the token."""


# ---- debounce -----------------------------------------------------------------------------------
@dataclass(frozen=True)
class Decision:
    state: str | None  # None until the first debounced state
    confidence: float
    changed: bool


class Debouncer:
    """Turns per-frame best person scores into a debounced room state.

    ``update(now, score)``: ``now`` is a monotonic time in seconds, ``score`` the best person
    confidence of the frame (0.0 when nobody was detected). A frame counts as "person seen" when
    ``score >= threshold``. Confidence: occupied = max score of the current seen run; vacant =
    1 - max (sub-threshold) score of the current unseen run.
    """

    def __init__(
        self,
        occupied_after: float = OCCUPIED_AFTER_SECONDS,
        vacant_after: float = VACANT_AFTER_SECONDS,
        threshold: float = DETECTION_THRESHOLD,
    ) -> None:
        self.occupied_after = occupied_after
        self.vacant_after = vacant_after
        self.threshold = threshold
        self.state: str | None = None
        self.confidence = 0.0
        self._seen_since: float | None = None
        self._unseen_since: float | None = None
        self._run_max = 0.0

    def update(self, now: float, score: float) -> Decision:
        if not math.isfinite(score):
            score = 0.0
        score = min(1.0, max(0.0, score))
        seen = score >= self.threshold
        if seen:
            if self._seen_since is None:
                self._seen_since, self._unseen_since, self._run_max = now, None, 0.0
            self._run_max = max(self._run_max, score)
            candidate = "occupied" if now - self._seen_since >= self.occupied_after else None
            confidence = self._run_max
        else:
            if self._unseen_since is None:
                self._unseen_since, self._seen_since, self._run_max = now, None, 0.0
            self._run_max = max(self._run_max, score)
            candidate = "vacant" if now - self._unseen_since >= self.vacant_after else None
            confidence = 1.0 - self._run_max
        changed = False
        if candidate is not None:
            changed = candidate != self.state
            self.state = candidate
            self.confidence = round(confidence, 2)
        return Decision(self.state, self.confidence, changed)


# ---- payload ------------------------------------------------------------------------------------
def build_payload(state: str, confidence: float) -> dict[str, Any]:
    """The complete request body: exactly ``state`` + ``confidence`` (US-035-AC5)."""
    if state not in STATES:
        raise ValueError("state must be occupied or vacant")
    if isinstance(confidence, bool) or not isinstance(confidence, (int, float)) or not math.isfinite(confidence):
        raise ValueError("confidence must be a finite number")
    return {"state": state, "confidence": round(min(1.0, max(0.0, float(confidence))), 2)}


# ---- panel URL / token -----------------------------------------------------------------------------
def panel_endpoint(panel_url: str, room: str) -> str:
    """``http://127.0.0.1:<port>/api/camera/<room>``; any non-loopback target is refused (SR-CAM-05)."""
    parts = urllib.parse.urlsplit(panel_url)
    if parts.scheme != "http":
        raise BridgeError("panel URL must use http:// on the loopback interface")
    if parts.username or parts.password or parts.query or parts.fragment or parts.path not in ("", "/"):
        raise BridgeError("panel URL must be just http://127.0.0.1:<port>")
    if (parts.hostname or "").lower() not in _LOOPBACK_NAMES:
        raise BridgeError("panel URL host must be 127.0.0.1 or localhost")
    try:
        port = parts.port or 80
    except ValueError as exc:
        raise BridgeError("panel URL port is invalid") from exc
    if not room or not all(c.islower() or c.isdigit() or c == "-" for c in room) or len(room) > 32:
        raise BridgeError("--room must be a room id like 'orion'")
    # Always the literal 127.0.0.1 (no name resolution, no IPv6/hosts-file surprises).
    return f"http://127.0.0.1:{port}/api/camera/{room}"


def _parse_env_file(path: Path, key: str) -> str | None:
    """Read only ``key`` from a dotenv file; other lines are ignored and never kept."""
    try:
        lines = path.read_text(encoding="utf-8").splitlines()
    except OSError:
        return None
    for line in lines:
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        if stripped.startswith("export "):
            stripped = stripped[len("export ") :].lstrip()
        name, sep, value = stripped.partition("=")
        if not sep or name.strip() != key:
            continue
        value = value.strip()
        if len(value) >= 2 and value[0] == value[-1] and value[0] in ("'", '"'):
            value = value[1:-1]
        return value or None
    return None


def load_token(env: Mapping[str, str] | None = None, env_file: Path | None = None) -> str:
    """Token from ``CAMERA_BRIDGE_TOKEN`` (env) else the repo-root ``.env``. Never printed or logged."""
    env = os.environ if env is None else env
    token = env.get(TOKEN_ENV, "").strip() or _parse_env_file(env_file or REPO_ROOT / ".env", TOKEN_ENV)
    if not token or len(token) < 32:
        raise BridgeError(f"{TOKEN_ENV} is not set (or shorter than 32 chars) in the environment or the repo .env")
    return token


# ---- HTTP client ------------------------------------------------------------------------------------
class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args: Any, **kwargs: Any) -> None:
        return None  # never follow a redirect away from the panel


class PanelClient:
    """POSTs ``{state, confidence}`` to the panel. Proxies ignored (``ProxyHandler({})``)."""

    def __init__(self, endpoint: str, token: str, timeout: float = 3.0) -> None:
        self.endpoint = endpoint
        self._token = token
        self._timeout = timeout
        self._opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), _NoRedirect())
        self._last_problem: str | None = None

    def build_request(self, state: str, confidence: float) -> urllib.request.Request:
        body = json.dumps(build_payload(state, confidence), separators=(",", ":")).encode("utf-8")
        request = urllib.request.Request(self.endpoint, data=body, method="POST")
        request.add_header("Content-Type", "application/json")
        request.add_unredirected_header("Authorization", f"Bearer {self._token}")
        return request

    def post(self, state: str, confidence: float) -> int | None:
        """Send one signal. Returns the HTTP status (None if the panel is unreachable)."""
        request = self.build_request(state, confidence)
        status: int | None
        try:
            with self._opener.open(request, timeout=self._timeout) as response:
                status = int(response.status)
                response.read(256)
        except urllib.error.HTTPError as exc:
            status = int(exc.code)
            exc.close()
        except (urllib.error.URLError, OSError) as exc:
            status = None
            self._report(f"panel unreachable ({type(exc).__name__})")
            return status
        if status == 200:
            if self._last_problem is not None:
                log.info("panel accepts camera signals again")
            self._last_problem = None
        else:
            self._report(_STATUS_HINTS.get(status, f"panel answered HTTP {status}"))
        return status

    def _report(self, problem: str) -> None:
        if problem != self._last_problem:  # log each distinct problem once, not every 2 s
            log.warning("%s", problem)
            self._last_problem = problem


_STATUS_HINTS = {
    401: "panel rejected the token (401): check CAMERA_BRIDGE_TOKEN matches the simulator's",
    403: "panel rejected the request (403)",
    404: "unknown room (404)",
    409: "room is not in Camera mode on the panel (409): signal ignored",
    429: "rate limited by the panel (429)",
    503: "camera endpoint disabled on the panel (503): CAMERA_BRIDGE_TOKEN not set for the simulator",
}


# ---- weights integrity ------------------------------------------------------------------------------
def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def verify_weights(path: Path, expected: str = WEIGHTS_SHA256) -> Path:
    """Refuse to load model weights whose SHA-256 differs from the pinned value (SR-CAM-06)."""
    if not path.is_file():
        raise BridgeError(f"weights not found: {path} (run: python tools/camera-bridge/fetch_weights.py)")
    actual = sha256_file(path)
    if actual != expected.lower():
        raise BridgeError(f"weights SHA-256 mismatch for {path.name}: refusing to load")
    return path
