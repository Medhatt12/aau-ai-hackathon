"""FEAT-014 control panel: stdlib HTTP server (no new dependency, ARCH-DEC-ITER03-4).

Request handling is a pure function of (method, path, headers, body) in :class:`PanelApp` so it can be
tested without sockets; :func:`start_panel` wraps it in a ``ThreadingHTTPServer`` daemon thread.

Security (docs/security/security-requirements.md §8b): Host allow-list (SR-PNL-02), JSON-only POST +
Origin allow-list, no CORS (SR-PNL-03), exact-key validation, 1 KB bodies (SR-PNL-04), strict browser
headers and a fixed static map (SR-PNL-05), access log = method/path/status/duration only (SR-PNL-06),
camera endpoint: ``Authorization: Bearer`` + ``hmac.compare_digest``, 503 without a usable token,
409 outside Camera mode, ~10 req/s (SR-CAM-01/02). The panel never talks to the backend.
"""

from __future__ import annotations

import hmac
import json
import logging
import math
import re
import socket
import sys
import threading
import time
from collections.abc import Callable, Mapping
from dataclasses import dataclass, field
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from importlib import resources
from typing import Any

from .config import ConfigError
from .panel_state import (
    CAMERA_STATES,
    CAMERA_TIMEOUT_SECONDS,
    DEVICE_STATES,
    NOISE_MAX_DBA,
    NOISE_MIN_DBA,
    OCCUPANCY_VALUES,
    SOURCES,
    PanelStore,
)

log = logging.getLogger(__name__)

PANEL_PORT = 8090  # fixed (not env-configurable); compose publishes 127.0.0.1:8090 only (SR-PNL-01)
# Native runs listen on loopback only; the container sets SIM_PANEL_BIND=0.0.0.0 (SR-PNL-01, REV F01).
PANEL_BIND = "127.0.0.1"
PANEL_BIND_ENV = "SIM_PANEL_BIND"
PANEL_BIND_ALLOWED = ("127.0.0.1", "0.0.0.0", "::1", "localhost")
MAX_BODY_BYTES = 1024
CONNECTION_TIMEOUT_SECONDS = 10
CAMERA_RATE_PER_SECOND = 10.0
MIN_TOKEN_LENGTH = 32
_PLACEHOLDER_MARKERS = ("change", "placeholder", "example", "replace", "your-", "xxxx", "todo")
_ROOM_PATH = re.compile(r"^/api/(rooms|camera)/([a-z0-9][a-z0-9-]{0,31})$")
_ROOM_UPDATE_KEYS = frozenset({"source", "occupancy", "noiseEnabled", "noiseDbA", "device"})
_CAMERA_KEYS = frozenset({"state", "confidence"})
SECURITY_HEADERS: tuple[tuple[str, str], ...] = (
    (
        "Content-Security-Policy",
        (
            "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self'; "
            "base-uri 'none'; form-action 'none'; frame-ancestors 'none'"
        ),
    ),
    ("X-Frame-Options", "DENY"),
    ("X-Content-Type-Options", "nosniff"),
    ("Referrer-Policy", "no-referrer"),
    ("Cache-Control", "no-store"),
)
# Fixed in-package map: no filesystem path is ever built from the URL (SR-PNL-05).
STATIC_FILES: dict[str, tuple[str, str]] = {
    "/": ("panel_index.html", "text/html; charset=utf-8"),
    "/panel.js": ("panel.js", "text/javascript; charset=utf-8"),
    "/panel.css": ("panel.css", "text/css; charset=utf-8"),
}
JSON_TYPE = "application/json"


@dataclass(frozen=True)
class Response:
    status: int
    body: bytes
    content_type: str = JSON_TYPE
    headers: tuple[tuple[str, str], ...] = field(default_factory=tuple)


def json_response(status: int, data: Any, headers: tuple[tuple[str, str], ...] = ()) -> Response:
    return Response(status, json.dumps(data, separators=(",", ":")).encode("utf-8"), JSON_TYPE, headers)


def error(status: int, code: str, headers: tuple[tuple[str, str], ...] = ()) -> Response:
    """Generic JSON error: a stable code, never a traceback or echoed input (SR-PNL-06)."""
    return json_response(status, {"error": code}, headers)


class _BadRequest(Exception):
    def __init__(self, code: str = "body.invalid") -> None:
        super().__init__(code)
        self.code = code


def _reject_constant(name: str) -> Any:
    raise _BadRequest("body.invalid")  # NaN / Infinity / -Infinity (SR-PNL-04)


def panel_bind_from_env(env: Mapping[str, str]) -> str:
    """``SIM_PANEL_BIND`` (default ``127.0.0.1``); anything outside the allow-list fails closed."""
    raw = env.get(PANEL_BIND_ENV, "").strip()
    if not raw:
        return PANEL_BIND
    if raw not in PANEL_BIND_ALLOWED:
        raise ConfigError(f"{PANEL_BIND_ENV} must be one of {PANEL_BIND_ALLOWED}, got {raw!r}")
    return raw


def _finite_number(value: Any) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise _BadRequest()
    try:
        number = float(value)  # huge JSON integers raise OverflowError (REV F02)
    except (OverflowError, ValueError) as exc:
        raise _BadRequest() from exc
    if not math.isfinite(number):
        raise _BadRequest()
    return number


def validate_room_update(data: Any) -> dict[str, Any]:
    """Exact key allow-list for ``POST /api/rooms/{roomId}`` (partial update, >= 1 key)."""
    if not isinstance(data, dict) or not data or not set(data) <= _ROOM_UPDATE_KEYS:
        raise _BadRequest()
    out: dict[str, Any] = {}
    if "source" in data:
        if not isinstance(data["source"], str) or data["source"] not in SOURCES:
            raise _BadRequest()
        out["source"] = data["source"]
    if "occupancy" in data:
        if not isinstance(data["occupancy"], str) or data["occupancy"] not in OCCUPANCY_VALUES:
            raise _BadRequest()
        out["occupancy"] = data["occupancy"]
    if "noiseEnabled" in data:
        if not isinstance(data["noiseEnabled"], bool):
            raise _BadRequest()
        out["noiseEnabled"] = data["noiseEnabled"]
    if "noiseDbA" in data:
        level = _finite_number(data["noiseDbA"])
        if not NOISE_MIN_DBA <= level <= NOISE_MAX_DBA:
            raise _BadRequest()
        out["noiseDbA"] = min(NOISE_MAX_DBA, max(NOISE_MIN_DBA, round(level, 1)))
    if "device" in data:
        if not isinstance(data["device"], str) or data["device"] not in DEVICE_STATES:
            raise _BadRequest()
        out["device"] = data["device"]
    return out


def validate_camera_signal(data: Any) -> tuple[str, float]:
    """Body must be exactly ``{"state": "occupied"|"vacant", "confidence": 0..1}`` (US-035-AC5)."""
    if not isinstance(data, dict) or set(data) != _CAMERA_KEYS:
        raise _BadRequest()
    state = data["state"]
    if not isinstance(state, str) or state not in CAMERA_STATES:
        raise _BadRequest()
    confidence = _finite_number(data["confidence"])
    if not 0.0 <= confidence <= 1.0:
        raise _BadRequest()
    return state, confidence


def camera_token_usable(token: str | None) -> bool:
    """SR-CAM-01: unset, short (< 32 chars) or placeholder-looking tokens disable the camera endpoint."""
    if not token or len(token) < MIN_TOKEN_LENGTH or token.strip() != token:
        return False
    lowered = token.lower()
    return not any(marker in lowered for marker in _PLACEHOLDER_MARKERS)


class RateLimiter:
    """Token bucket (capacity = rate) for the camera endpoint (~10 req/s, SR-CAM-02)."""

    def __init__(self, rate: float, monotonic: Callable[[], float]) -> None:
        self._rate = rate
        self._tokens = rate
        self._monotonic = monotonic
        self._last = monotonic()
        self._lock = threading.Lock()

    def allow(self) -> bool:
        with self._lock:
            now = self._monotonic()
            self._tokens = min(self._rate, self._tokens + (now - self._last) * self._rate)
            self._last = now
            if self._tokens >= 1.0:
                self._tokens -= 1.0
                return True
            return False


def _load_static() -> dict[str, bytes]:
    base = resources.files("spacepulse_simulator")
    return {name: base.joinpath(name).read_bytes() for name, _ in STATIC_FILES.values()}


Headers = Any  # http.server's email.message.Message or a plain mapping (tests)


def _header(headers: Headers, name: str) -> str | None:
    """Single header value; a repeated security-relevant header is treated as invalid."""
    get_all = getattr(headers, "get_all", None)
    if get_all is not None:
        values = get_all(name) or []
    else:
        values = [v for k, v in headers.items() if k.lower() == name.lower()]
    if len(values) > 1:
        raise _BadRequest("header.duplicate")
    return values[0] if values else None


class PanelApp:
    def __init__(
        self,
        store: PanelStore,
        camera_token: str | None,
        *,
        port: int = PANEL_PORT,
        monotonic: Callable[[], float] = time.monotonic,
        static: dict[str, bytes] | None = None,
    ) -> None:
        self.store = store
        self._token = camera_token.encode("utf-8") if camera_token and camera_token_usable(camera_token) else None
        self._hosts = frozenset({f"localhost:{port}", f"127.0.0.1:{port}"})
        self._origins = frozenset({f"http://localhost:{port}", f"http://127.0.0.1:{port}"})
        self._limiter = RateLimiter(CAMERA_RATE_PER_SECOND, monotonic)
        self._static = static if static is not None else _load_static()

    @property
    def camera_enabled(self) -> bool:
        return self._token is not None

    def handle(self, method: str, raw_path: str, headers: Headers, read_body: Callable[[int], bytes]) -> Response:
        try:
            return self._handle(method, raw_path.split("?", 1)[0].split("#", 1)[0], headers, read_body)
        except _BadRequest as exc:
            return error(400, exc.code)

    def _handle(self, method: str, path: str, headers: Headers, read_body: Callable[[int], bytes]) -> Response:
        host = _header(headers, "Host")
        if host is None or host.lower() not in self._hosts:
            return error(403, "host.forbidden")  # DNS-rebinding guard on every request (SR-PNL-02)
        match = _ROOM_PATH.match(path)
        if method == "GET":
            if path in STATIC_FILES:
                name, content_type = STATIC_FILES[path]
                return Response(200, self._static[name], content_type)
            if path == "/api/rooms":
                return json_response(200, self._rooms_dto())
            if match:
                return error(405, "method.not-allowed", (("Allow", "POST"),))  # GET never changes state
            return error(404, "not-found")
        if method != "POST":
            return error(405, "method.not-allowed", (("Allow", "GET, POST"),))  # incl. OPTIONS: no CORS
        if not match:
            return error(404, "not-found")
        kind, room_id = match.group(1), match.group(2)
        camera = kind == "camera"

        origin = _header(headers, "Origin")
        if origin is None:
            if not camera:  # browsers always send Origin on POST; only the bridge (no browser) omits it
                return error(403, "origin.forbidden")
        elif origin not in self._origins:
            return error(403, "origin.forbidden")
        content_type = _header(headers, "Content-Type") or ""
        if content_type.split(";", 1)[0].strip().lower() != JSON_TYPE:
            return error(415, "content-type.unsupported")
        if _header(headers, "Transfer-Encoding") is not None:
            return error(411, "length.required")
        raw_length = _header(headers, "Content-Length")
        if raw_length is None:
            return error(411, "length.required")
        if not (raw_length.isascii() and raw_length.isdigit()):  # non-ASCII digits -> 400 (SEC F03)
            return error(400, "body.invalid")
        length = int(raw_length)
        if length > MAX_BODY_BYTES:
            return error(413, "body.too-large")

        if camera:
            if self._token is None:
                return error(503, "camera.disabled")
            if not self._authorized(_header(headers, "Authorization")):
                return error(401, "auth.required", (("WWW-Authenticate", "Bearer"),))
            if not self._limiter.allow():
                return error(429, "rate.limited", (("Retry-After", "1"),))

        data = self._parse(read_body(length) if length else b"", length)
        if not self.store.has_room(room_id):
            return error(404, "room.not-found")  # Atlas / unknown rooms
        if camera:
            state, confidence = validate_camera_signal(data)
            if not self.store.camera_signal(room_id, state, confidence):
                return error(409, "room.not-camera")  # Manual room: nothing stored or published
            return json_response(200, {"applied": True})
        self.store.update(room_id, validate_room_update(data))
        return json_response(200, self.store.room_snapshot(room_id))

    def _authorized(self, header: str | None) -> bool:
        token = self._token
        if token is None or header is None:
            return False
        scheme, _, presented = header.partition(" ")
        if scheme.lower() != "bearer" or not presented:
            return False
        return hmac.compare_digest(presented.strip().encode("utf-8"), token)

    @staticmethod
    def _parse(body: bytes, length: int) -> Any:
        if len(body) != length:
            raise _BadRequest()
        try:
            return json.loads(body.decode("utf-8"), parse_constant=_reject_constant)
        except (UnicodeDecodeError, ValueError, RecursionError) as exc:
            raise _BadRequest() from exc

    def _rooms_dto(self) -> dict[str, Any]:
        return {
            "simulated": True,
            "cameraEnabled": self.camera_enabled,
            "cameraTimeoutSeconds": CAMERA_TIMEOUT_SECONDS,
            "rooms": self.store.snapshot(),
        }


class _PanelHandler(BaseHTTPRequestHandler):
    app: PanelApp
    timeout = CONNECTION_TIMEOUT_SECONDS  # per-connection socket timeout (SR-PNL-07)
    server_version = "spacepulse-sim-panel"
    sys_version = ""

    def _dispatch(self) -> None:
        started = time.monotonic()
        try:
            response = self.app.handle(self.command, self.path, self.headers, self.rfile.read)
        except Exception as exc:  # noqa: BLE001 - generic 500; no traceback in body or log (SR-PNL-06)
            log.error("panel handler error: %s", type(exc).__name__)
            response = error(500, "internal")
        self._send(response, started)

    do_GET = do_POST = do_PUT = do_DELETE = do_PATCH = do_OPTIONS = do_HEAD = do_TRACE = _dispatch

    def _send(self, response: Response, started: float | None = None) -> None:
        self.close_connection = True
        self.send_response_only(response.status)
        self.send_header("Content-Type", response.content_type)
        self.send_header("Content-Length", str(len(response.body)))
        for name, value in response.headers:
            self.send_header(name, value)
        for name, value in SECURITY_HEADERS:
            self.send_header(name, value)
        self.send_header("Connection", "close")
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(response.body)
        self._access_log(response.status, started)

    def send_error(self, code: int, message: str | None = None, explain: str | None = None) -> None:
        """Malformed request lines etc.: same generic JSON + security headers, nothing echoed."""
        if getattr(self, "request_version", "HTTP/0.9") == "HTTP/0.9":
            self.request_version = "HTTP/1.0"  # always emit a status line + headers
        self._send(error(code, "bad-request" if code < 500 else "internal"))

    def _access_log(self, status: int, started: float | None) -> None:
        # SR-PNL-06: method, path (no query string), status, duration. Never headers, cookies, bodies.
        method = getattr(self, "command", None) or "-"
        path = (getattr(self, "path", None) or "-").split("?", 1)[0][:100]
        duration_ms = (time.monotonic() - started) * 1000 if started is not None else 0.0
        log.info("panel %s %s %s %.0fms", method, path, status, duration_ms)

    def log_message(self, format: str, *args: Any) -> None:
        return  # the stdlib default would log the raw request line incl. query string


class _QuietServer(ThreadingHTTPServer):
    daemon_threads = True

    def handle_error(self, request: Any, client_address: Any) -> None:
        # Default prints a traceback to stderr; log only the exception type (no request data).
        log.warning("panel connection error: %s", type(sys.exc_info()[1]).__name__)


class _QuietServer6(_QuietServer):
    address_family = socket.AF_INET6


class PanelServer:
    """Panel HTTP server in a daemon thread. Failure here never stops device publishing."""

    def __init__(self, app: PanelApp, host: str = PANEL_BIND, port: int = PANEL_PORT) -> None:
        handler = type("PanelHandler", (_PanelHandler,), {"app": app})
        server_class = _QuietServer6 if ":" in host else _QuietServer
        self.httpd = server_class((host, port), handler)
        self.thread = threading.Thread(target=self._serve, name="panel-http", daemon=True)

    @property
    def port(self) -> int:
        return int(self.httpd.server_address[1])

    def _serve(self) -> None:
        try:
            self.httpd.serve_forever(poll_interval=0.5)
        except Exception as exc:  # noqa: BLE001 - must never take the simulator down
            log.error("control panel server stopped: %s", type(exc).__name__)

    def start(self) -> PanelServer:
        self.thread.start()
        return self

    def stop(self) -> None:
        self.httpd.shutdown()
        self.httpd.server_close()


def start_panel(
    store: PanelStore, camera_token: str | None, host: str = PANEL_BIND, port: int = PANEL_PORT
) -> PanelServer | None:
    """Start the panel; on any error log it and return None (the simulator keeps publishing)."""
    try:
        app = PanelApp(store, camera_token, port=PANEL_PORT)
        server = PanelServer(app, host, port).start()
    except Exception as exc:  # noqa: BLE001 - panel failure must not stop publishing (SR-PNL-07)
        log.error("control panel not started: %s", exc)
        return None
    log.info(
        "control panel listening on %s:%s (open http://localhost:%s; camera endpoint %s)",
        host,
        server.port,
        PANEL_PORT,
        "enabled" if app.camera_enabled else "disabled (token unset, short or placeholder)",
    )
    return server
