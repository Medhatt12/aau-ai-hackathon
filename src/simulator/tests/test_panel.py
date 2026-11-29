"""FEAT-014 control panel HTTP surface: SR-PNL-02…07 and SR-CAM-01/02 (pure app + one real server)."""

from __future__ import annotations

import http.client
import json
import logging
import socket
import time
from typing import Any

import pytest

from spacepulse_simulator.config import ConfigError, load_config
from spacepulse_simulator.panel import (
    MAX_BODY_BYTES,
    PANEL_BIND,
    STATIC_FILES,
    PanelApp,
    PanelServer,
    Response,
    camera_token_usable,
    panel_bind_from_env,
    start_panel,
)
from spacepulse_simulator.panel_state import PanelStore

from .conftest import base_env

TOKEN = "Zq8vN3kT7wLp2Rx9Hc4Jm6Ys1Bd5Gf0Ae"  # test-only, 34 chars, not a real secret
ORIGIN = "http://localhost:8090"


class Clock:
    def __init__(self) -> None:
        self.t = 1000.0

    def __call__(self) -> float:
        return self.t


@pytest.fixture
def clock() -> Clock:
    return Clock()


@pytest.fixture
def store(clock: Clock) -> PanelStore:
    return PanelStore(load_config(base_env()).devices, monotonic=clock)


@pytest.fixture
def app(store: PanelStore, clock: Clock) -> PanelApp:
    return PanelApp(store, TOKEN, monotonic=clock)


def call(
    app: PanelApp,
    method: str,
    path: str,
    body: Any = None,
    *,
    raw: bytes | None = None,
    host: str | None = "localhost:8090",
    origin: str | None = ORIGIN,
    ctype: str | None = "application/json",
    auth: str | None = None,
    length: str | None = "auto",
) -> Response:
    headers: dict[str, str] = {}
    data = raw if raw is not None else (json.dumps(body).encode("utf-8") if body is not None else b"")
    if host is not None:
        headers["Host"] = host
    if method == "POST":
        if origin is not None:
            headers["Origin"] = origin
        if ctype is not None:
            headers["Content-Type"] = ctype
        if length == "auto":
            headers["Content-Length"] = str(len(data))
        elif length is not None:
            headers["Content-Length"] = length
    if auth is not None:
        headers["Authorization"] = auth
    return app.handle(method, path, headers, lambda n: data[:n])


def camera(app: PanelApp, room: str, body: Any, *, auth: str | None = f"Bearer {TOKEN}", **kw: Any) -> Response:
    return call(app, "POST", f"/api/camera/{room}", body, origin=kw.pop("origin", None), auth=auth, **kw)


def code(resp: Response) -> str:
    return str(json.loads(resp.body)["error"])


# ---- SR-PNL-02 Host allow-list ---------------------------------------------------------------
@pytest.mark.parametrize("host", ["evil.example:8090", "localhost", "127.0.0.1:8080", "LOCALHOST.evil:8090", None])
def test_foreign_host_rejected_on_get_and_post(app: PanelApp, store: PanelStore, host: str | None) -> None:
    assert call(app, "GET", "/", host=host).status == 403
    assert call(app, "GET", "/api/rooms", host=host).status == 403
    before = store.snapshot()
    assert call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, host=host).status == 403
    assert store.snapshot() == before and not store.changed.is_set()


@pytest.mark.parametrize("host", ["localhost:8090", "127.0.0.1:8090"])
def test_allowed_hosts(app: PanelApp, host: str) -> None:
    assert call(app, "GET", "/", host=host).status == 200
    assert call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, host=host).status == 200


# ---- SR-PNL-03 CSRF ----------------------------------------------------------------------------
@pytest.mark.parametrize(
    "origin", [None, "null", "http://evil.example", "http://localhost:8091", "https://localhost:8090"]
)
def test_manual_post_needs_exact_origin(app: PanelApp, store: PanelStore, origin: str | None) -> None:
    resp = call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, origin=origin)
    assert resp.status == 403 and code(resp) == "origin.forbidden"
    assert store.snapshot()[0]["occupancy"] == "vacant" and not store.changed.is_set()


@pytest.mark.parametrize("ctype", [None, "text/plain", "application/x-www-form-urlencoded", "multipart/form-data"])
def test_non_json_content_type_415(app: PanelApp, store: PanelStore, ctype: str | None) -> None:
    assert call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, ctype=ctype).status == 415
    assert not store.changed.is_set()


def test_json_with_charset_accepted(app: PanelApp) -> None:
    resp = call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, ctype="application/json; charset=utf-8")
    assert resp.status == 200


@pytest.mark.parametrize("method", ["OPTIONS", "PUT", "DELETE", "PATCH"])
def test_other_methods_405_without_cors(app: PanelApp, method: str) -> None:
    resp = call(app, method, "/api/rooms/orion")
    assert resp.status == 405
    assert not any(name.lower().startswith("access-control") for name, _ in resp.headers)


def test_get_on_control_urls_is_405_and_side_effect_free(app: PanelApp, store: PanelStore) -> None:
    assert call(app, "GET", "/api/rooms/orion").status == 405
    assert call(app, "GET", "/api/camera/orion").status == 405
    assert not store.changed.is_set()


# ---- SR-PNL-04 input validation ----------------------------------------------------------------
def test_missing_length_411_and_oversized_body_413(app: PanelApp, store: PanelStore) -> None:
    assert call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, length=None).status == 411
    big = json.dumps({"occupancy": "occupied", "pad": "x" * 5000}).encode()
    assert call(app, "POST", "/api/rooms/orion", raw=big).status == 413
    assert call(app, "POST", "/api/rooms/orion", raw=b"{" + b" " * MAX_BODY_BYTES + b"}").status == 413
    assert call(app, "POST", "/api/rooms/orion", {"occupancy": "occupied"}, length="-1").status == 400
    assert not store.changed.is_set()


@pytest.mark.parametrize("length", ["\u00b2", "\u0663", "1\u00b2", " 2", "+2"])
def test_non_ascii_or_signed_content_length_400(app: PanelApp, store: PanelStore, length: str) -> None:
    """SEC-FEAT-014-c1-F03: non-ASCII digits (latin-1 header decoding) give 400, not 500."""
    resp = call(app, "POST", "/api/rooms/orion", raw=b"{}", length=length)
    assert resp.status == 400 and code(resp) == "body.invalid"
    assert not store.changed.is_set()


@pytest.mark.parametrize(
    "body",
    [
        {},
        [],
        "occupied",
        {"occupancy": "occupied", "image": "AAAA"},
        {"boxes": []},
        {"occupancy": "busy"},
        {"occupancy": True},
        {"source": "auto"},
        {"device": "offline"},
        {"device": "offline-graceful"},
        {"noiseEnabled": "true"},
        {"noiseEnabled": 1},
        {"noiseDbA": 19.9},
        {"noiseDbA": 130.1},
        {"noiseDbA": True},
        {"noiseDbA": "50"},
        {"noiseDbA": None},
        {"noiseDbA": 10**400},
        {"noiseDbA": -(10**400)},
    ],
)
def test_invalid_room_updates_rejected(app: PanelApp, store: PanelStore, body: Any) -> None:
    before = store.snapshot()
    resp = call(app, "POST", "/api/rooms/orion", body)
    assert resp.status == 400 and code(resp) == "body.invalid"
    assert store.snapshot() == before and not store.changed.is_set()


@pytest.mark.parametrize(
    "raw",
    [
        b'{"noiseDbA": NaN}',
        b'{"noiseDbA": Infinity}',
        b'{"noiseDbA": -Infinity}',
        b'{"noiseDbA": 1e999}',
        b"\xff\xfe{}",
        b"{not json",
        b"",
    ],
)
def test_non_finite_and_malformed_json_rejected(app: PanelApp, store: PanelStore, raw: bytes) -> None:
    assert call(app, "POST", "/api/rooms/orion", raw=raw).status == 400
    assert not store.changed.is_set()


@pytest.mark.parametrize("level", [20, 20.0, 35.5, 130, 130.0])
def test_noise_boundaries_accepted(app: PanelApp, store: PanelStore, level: float) -> None:
    resp = call(app, "POST", "/api/rooms/orion", {"noiseDbA": level})
    assert resp.status == 200
    assert json.loads(resp.body)["noiseDbA"] == float(level)


def test_full_valid_update_returns_room_dto(app: PanelApp) -> None:
    body = {
        "source": "manual",
        "occupancy": "unknown",
        "noiseEnabled": False,
        "noiseDbA": 61,
        "device": "offline_silent",
    }
    resp = call(app, "POST", "/api/rooms/vega", body)
    assert resp.status == 200
    dto = json.loads(resp.body)
    assert (dto["roomId"], dto["occupancy"], dto["noiseEnabled"], dto["noiseDbA"], dto["device"]) == (
        "vega",
        "unknown",
        False,
        61.0,
        "offline_silent",
    )


@pytest.mark.parametrize("room", ["atlas", "nope", "ORION"])
def test_unknown_room(app: PanelApp, room: str) -> None:
    assert call(app, "POST", f"/api/rooms/{room}", {"occupancy": "occupied"}).status in (404,)


@pytest.mark.parametrize("path", ["/../", "/%2e%2e/", "/../../etc/passwd", "/panel.js/..", "/index.html", "/static/x"])
def test_static_map_only(app: PanelApp, path: str) -> None:
    assert call(app, "GET", path).status == 404


# ---- SR-PNL-06 DTO / secrets -----------------------------------------------------------------------
def test_rooms_dto_key_allow_list_and_no_secrets(app: PanelApp) -> None:
    resp = call(app, "GET", "/api/rooms")
    assert resp.status == 200
    data = json.loads(resp.body)
    assert set(data) == {"simulated", "cameraEnabled", "cameraTimeoutSeconds", "rooms"}
    assert data["simulated"] is True and data["cameraEnabled"] is True
    assert [r["roomId"] for r in data["rooms"]] == ["orion", "vega", "lyra", "nova", "polaris", "cygnus"]
    for room in data["rooms"]:
        assert set(room) == {
            "roomId",
            "deviceId",
            "source",
            "occupancy",
            "noiseEnabled",
            "noiseDbA",
            "device",
            "effectiveState",
            "effectiveConfidence",
            "camera",
            "last",
            "indicator",  # FEAT-007 design §8 S8
        }
    for path in STATIC_FILES:
        assert TOKEN.encode() not in call(app, "GET", path).body
    assert TOKEN.encode() not in resp.body
    assert b"test-only-not-a-secret" not in resp.body


def test_static_assets_safe_and_labelled(app: PanelApp) -> None:
    html = call(app, "GET", "/").body.decode()
    js = call(app, "GET", "/panel.js").body.decode()
    assert "SIMULATED" in html and "SIMULATED" in js
    for text in (html, js):
        assert "innerHTML" not in text and "outerHTML" not in text and "onclick=" not in text.lower()
        assert "eval(" not in text
    # the only <script> tag is the external one (no inline script)
    assert html.count("<script") == 1 and '<script src="/panel.js" defer></script>' in html


# ---- SR-CAM-01 token / SR-CAM-02 bounded effect ----------------------------------------------------
@pytest.mark.parametrize(
    "token", [None, "", "short", "x" * 31, "change-me-to-a-long-random-token-value-123", " " + "a" * 40]
)
def test_camera_disabled_without_usable_token(store: PanelStore, token: str | None) -> None:
    assert camera_token_usable(token) is False
    app = PanelApp(store, token)
    store.update("orion", {"source": "camera"})
    store.changed.clear()
    header = f"Bearer {token}" if token else f"Bearer {TOKEN}"
    resp = camera(app, "orion", {"state": "occupied", "confidence": 0.9}, auth=header)
    assert resp.status == 503 and code(resp) == "camera.disabled"
    assert store.effective("orion") == ("unknown", 0.0) and not store.changed.is_set()
    assert json.loads(call(app, "GET", "/api/rooms").body)["cameraEnabled"] is False


@pytest.mark.parametrize(
    "auth", [None, "", "Bearer", "Bearer ", f"Bearer {TOKEN[:-1]}", f"Bearer {TOKEN}x", f"Basic {TOKEN}", TOKEN]
)
def test_camera_wrong_token_401(app: PanelApp, store: PanelStore, auth: str | None) -> None:
    store.update("orion", {"source": "camera"})
    store.changed.clear()
    resp = camera(app, "orion", {"state": "vacant", "confidence": 0.9}, auth=auth)
    assert resp.status == 401
    assert store.effective("orion") == ("unknown", 0.0) and not store.changed.is_set()


def test_camera_on_manual_room_409_and_nothing_stored(app: PanelApp, store: PanelStore) -> None:
    resp = camera(app, "orion", {"state": "occupied", "confidence": 0.9})
    assert resp.status == 409 and code(resp) == "room.not-camera"
    assert store.snapshot()[0]["camera"] is None and store.effective("orion") == ("vacant", 0.95)


def test_camera_signal_applies_only_to_its_room(app: PanelApp, store: PanelStore) -> None:
    store.update("orion", {"source": "camera"})
    before = [r for r in store.snapshot() if r["roomId"] != "orion"]
    resp = camera(app, "orion", {"state": "occupied", "confidence": 0.87})
    assert resp.status == 200 and json.loads(resp.body) == {"applied": True}
    assert store.effective("orion") == ("occupied", 0.87)
    assert [r for r in store.snapshot() if r["roomId"] != "orion"] == before


@pytest.mark.parametrize(
    "body",
    [
        {"state": "occupied"},
        {"state": "occupied", "confidence": 0.9, "image": "AAAA"},
        {"state": "occupied", "confidence": 0.9, "boxes": [[1, 2, 3, 4]]},
        {"state": "occupied", "confidence": 0.9, "room": "vega"},
        {"state": "unknown", "confidence": 0.5},
        {"state": "occupied", "confidence": -0.01},
        {"state": "occupied", "confidence": 1.01},
        {"state": "occupied", "confidence": True},
        {"state": "occupied", "confidence": "0.9"},
        {"state": "occupied", "confidence": 10**400},
        {"state": "occupied", "confidence": -(10**400)},
    ],
)
def test_camera_body_exactly_state_and_confidence(app: PanelApp, store: PanelStore, body: Any) -> None:
    store.update("orion", {"source": "camera"})
    store.changed.clear()
    assert camera(app, "orion", body).status == 400
    assert store.effective("orion") == ("unknown", 0.0) and not store.changed.is_set()


@pytest.mark.parametrize("confidence", [0, 0.0, 1, 1.0])
def test_camera_confidence_boundaries(app: PanelApp, store: PanelStore, confidence: float) -> None:
    store.update("orion", {"source": "camera"})
    assert camera(app, "orion", {"state": "vacant", "confidence": confidence}).status == 200


def test_camera_foreign_origin_rejected_missing_origin_allowed(app: PanelApp, store: PanelStore) -> None:
    store.update("orion", {"source": "camera"})
    body = {"state": "occupied", "confidence": 0.9}
    assert camera(app, "orion", body, origin="http://evil.example").status == 403
    assert camera(app, "orion", body, origin="null").status == 403
    assert camera(app, "orion", body, origin=ORIGIN).status == 200
    assert camera(app, "orion", body).status == 200


def test_camera_rate_limited(app: PanelApp, store: PanelStore, clock: Clock) -> None:
    store.update("orion", {"source": "camera"})
    body = {"state": "occupied", "confidence": 0.9}
    statuses = [camera(app, "orion", body).status for _ in range(12)]
    assert statuses[:10] == [200] * 10 and statuses[10:] == [429, 429]
    clock.t += 1.0
    assert camera(app, "orion", body).status == 200


def test_unauthenticated_flood_does_not_consume_rate_budget(app: PanelApp, store: PanelStore) -> None:
    store.update("orion", {"source": "camera"})
    for _ in range(50):
        assert camera(app, "orion", {"state": "vacant", "confidence": 0.9}, auth="Bearer nope").status == 401
    assert camera(app, "orion", {"state": "vacant", "confidence": 0.9}).status == 200


# ---- real server: headers, logging, robustness (SR-PNL-05/06/07) ------------------------------------
@pytest.fixture
def server(store: PanelStore) -> Any:
    srv = PanelServer(PanelApp(store, TOKEN), host="127.0.0.1", port=0).start()
    yield srv
    srv.stop()


def fetch(server: PanelServer, method: str, path: str, body: bytes | None = None, **headers: str) -> Any:
    conn = http.client.HTTPConnection("127.0.0.1", server.port, timeout=5)
    hdrs = {"Host": "localhost:8090", **{k.replace("_", "-"): v for k, v in headers.items()}}
    conn.request(method, path, body=body, headers=hdrs)
    resp = conn.getresponse()
    data = resp.read()
    conn.close()
    return resp, data


EXPECTED_HEADERS = {
    "Content-Security-Policy": "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; "
    "img-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'",
    "X-Frame-Options": "DENY",
    "X-Content-Type-Options": "nosniff",
    "Referrer-Policy": "no-referrer",
    "Cache-Control": "no-store",
}


@pytest.mark.parametrize("path", ["/", "/panel.js", "/api/rooms", "/nope"])
def test_security_headers_on_every_response(server: PanelServer, path: str) -> None:
    resp, _ = fetch(server, "GET", path)
    for name, value in EXPECTED_HEADERS.items():
        assert resp.getheader(name) == value
    assert not any(h.lower().startswith("access-control") for h in resp.headers)


def test_options_has_no_cors_headers(server: PanelServer) -> None:
    resp, _ = fetch(server, "OPTIONS", "/api/rooms/orion", Origin="http://evil.example")
    assert resp.status == 405
    assert not any(h.lower().startswith("access-control") for h in resp.headers)


def test_real_post_roundtrip_and_access_log_has_no_secrets(server: PanelServer, store: PanelStore, caplog) -> None:
    caplog.set_level(logging.DEBUG)
    body = json.dumps({"occupancy": "occupied"}).encode()
    resp, data = fetch(
        server,
        "POST",
        "/api/rooms/orion?marker=QUERYMARKER",
        body,
        Origin=ORIGIN,
        Content_Type="application/json",
        Cookie="__Host-spacepulse=COOKIEMARKER",
        Authorization="Bearer AUTHMARKER",
    )
    assert resp.status == 200 and json.loads(data)["occupancy"] == "occupied"
    store.update("orion", {"source": "camera"})
    resp, _ = fetch(
        server,
        "POST",
        "/api/camera/orion",
        b'{"state":"occupied","confidence":0.5}',
        Content_Type="application/json",
        Authorization=f"Bearer {TOKEN}",
    )
    assert resp.status == 200
    deadline = time.monotonic() + 2
    while "panel POST /api/camera/orion 200" not in caplog.text and time.monotonic() < deadline:
        time.sleep(0.02)
    assert "panel POST /api/rooms/orion 200" in caplog.text
    for marker in ("QUERYMARKER", "COOKIEMARKER", "AUTHMARKER", TOKEN, '"occupied"'):
        assert marker not in caplog.text


def test_handler_exception_gives_generic_500(server: PanelServer, monkeypatch, caplog) -> None:
    app = server.httpd.RequestHandlerClass.app  # type: ignore[attr-defined]

    def boom(*args: Any, **kwargs: Any) -> Response:
        raise RuntimeError("SECRET-DETAIL in traceback")

    monkeypatch.setattr(app, "handle", boom)
    resp, data = fetch(server, "GET", "/api/rooms")
    assert resp.status == 500
    assert json.loads(data) == {"error": "internal"}
    assert b"Traceback" not in data and b"SECRET-DETAIL" not in data
    assert "SECRET-DETAIL" not in caplog.text


def test_slow_client_does_not_block_other_requests(server: PanelServer) -> None:
    slow = socket.create_connection(("127.0.0.1", server.port), timeout=5)
    try:
        slow.sendall(b"POST /api/rooms/orion HTTP/1.1\r\nHost: localhost:8090\r\n")  # never finishes
        started = time.monotonic()
        resp, _ = fetch(server, "GET", "/api/rooms")
        assert resp.status == 200
        assert time.monotonic() - started < 2
    finally:
        slow.close()


def test_malformed_request_line_gets_generic_json(server: PanelServer) -> None:
    sock = socket.create_connection(("127.0.0.1", server.port), timeout=5)
    try:
        sock.sendall(b"GARBAGE\r\n\r\n")
        data = b""
        while chunk := sock.recv(4096):  # server closes the connection after the response
            data += chunk
    finally:
        sock.close()
    assert b"400" in data.split(b"\r\n", 1)[0]
    assert b"X-Frame-Options: DENY" in data and b'{"error":"bad-request"}' in data


# ---- REV-FEAT-014 F01: bind address (native = loopback only; container sets SIM_PANEL_BIND=0.0.0.0) -----
def test_default_bind_is_loopback() -> None:
    assert PANEL_BIND == "127.0.0.1"
    assert panel_bind_from_env({}) == "127.0.0.1"
    assert panel_bind_from_env({"SIM_PANEL_BIND": ""}) == "127.0.0.1"
    assert panel_bind_from_env({"SIM_PANEL_BIND": "  "}) == "127.0.0.1"


@pytest.mark.parametrize("value", ["127.0.0.1", "0.0.0.0", "::1", "localhost", " 0.0.0.0 "])
def test_bind_env_override_allow_list(value: str) -> None:
    assert panel_bind_from_env({"SIM_PANEL_BIND": value}) == value.strip()


@pytest.mark.parametrize("value", ["192.168.1.10", "::", "10.0.0.1", "example.com", "0.0.0.0:8090", "LOCALHOST"])
def test_bind_env_outside_allow_list_fails_closed(value: str) -> None:
    with pytest.raises(ConfigError, match="SIM_PANEL_BIND"):
        panel_bind_from_env({"SIM_PANEL_BIND": value})


def test_start_panel_listens_on_loopback_by_default(store: PanelStore, caplog) -> None:
    caplog.set_level(logging.INFO)
    srv = start_panel(store, TOKEN[:10], port=0)
    assert srv is not None
    try:
        assert srv.httpd.server_address[0] == "127.0.0.1"
        resp, _ = fetch(srv, "GET", "/api/rooms")
        assert resp.status == 200
    finally:
        srv.stop()
    # SEC-FEAT-014-c1-F05: clear reason, token never printed
    assert "camera endpoint disabled (token unset, short or placeholder)" in caplog.text
    assert TOKEN[:10] not in caplog.text


def test_main_rejects_unexpected_bind_before_starting(monkeypatch, tmp_path) -> None:
    import spacepulse_simulator.__main__ as entry

    for name, value in base_env(SIM_HEALTH_FILE=str(tmp_path / "hb"), SIM_PANEL_BIND="192.168.1.10").items():
        monkeypatch.setenv(name, value)
    for name in ("SIM_SCENARIO", "SIM_MODE", "SIM_CONFIG"):
        monkeypatch.delenv(name, raising=False)

    def no_runner(*args: Any, **kwargs: Any) -> Any:
        raise AssertionError("Runner must not be created")

    monkeypatch.setattr(entry, "Runner", no_runner)
    assert entry.main() == 2
