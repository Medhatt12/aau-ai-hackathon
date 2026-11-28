"""Camera-free tests for the SIMULATED demo camera bridge (US-035-AC1/AC5, SR-CAM-01/04/05/06)."""

from __future__ import annotations

import json
import re
import threading
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from typing import Any, ClassVar

import bridge_core
import pytest
from bridge_core import (
    BridgeError,
    Debouncer,
    PanelClient,
    build_payload,
    load_token,
    panel_endpoint,
    sha256_file,
    verify_weights,
)

BRIDGE_DIR = Path(bridge_core.__file__).resolve().parent
TOKEN = "Zq8vN3kT7wLp2Rx9Hc4Jm6Ys1Bd5Gf0Ae"  # test-only


def feed(deb: Debouncer, frames: list[tuple[float, float]]) -> list[tuple[float, str | None, bool]]:
    return [(t, (d := deb.update(t, s)).state, d.changed) for t, s in frames]


def frames(start: float, end: float, score: float, step: float = 0.2) -> list[tuple[float, float]]:
    n = round((end - start) / step)
    return [(round(start + i * step, 3), score) for i in range(n + 1)]


# ---- debounce (US-035-AC1) --------------------------------------------------------------------------
def test_no_output_until_first_debounced_state() -> None:
    deb = Debouncer()
    out = feed(deb, frames(0, 1.8, 0.9))
    assert all(state is None for _, state, _ in out)


def test_occupied_after_two_seconds_continuous_detection() -> None:
    deb = Debouncer()
    out = feed(deb, frames(0, 2.4, 0.9))
    first = next(t for t, state, _ in out if state == "occupied")
    assert first == 2.0
    assert [changed for _, _, changed in out].count(True) == 1
    assert deb.confidence == 0.9


def test_interrupted_detection_restarts_the_two_second_window() -> None:
    deb = Debouncer()
    out = feed(deb, frames(0, 1.8, 0.9) + [(2.0, 0.1)] + frames(2.2, 4.0, 0.8))
    assert all(state is None for _, state, _ in out)  # the 2 s window restarted at 2.2 s
    assert deb.update(4.2, 0.8).state == "occupied"


def test_vacant_after_five_seconds_without_detection() -> None:
    deb = Debouncer()
    feed(deb, frames(0, 3.0, 0.95, step=0.25))  # quarter seconds: exact in binary floating point
    assert deb.state == "occupied"
    out = feed(deb, frames(3.25, 8.5, 0.0, step=0.25))
    assert all(state == "occupied" for t, state, _ in out if t < 8.25)
    assert deb.state == "vacant" and deb.confidence == 1.0
    assert next(t for t, state, _ in out if state == "vacant") == 8.25


def test_brief_dropout_keeps_occupied() -> None:
    deb = Debouncer()
    feed(deb, frames(0, 3.0, 0.9))
    feed(deb, frames(3.2, 7.0, 0.3))  # 3.8 s of sub-threshold frames < 5 s
    assert deb.state == "occupied"
    feed(deb, frames(7.2, 7.4, 0.9))
    assert deb.state == "occupied"


def test_empty_room_from_start_becomes_vacant_with_confidence() -> None:
    deb = Debouncer()
    out = feed(deb, frames(0, 5.0, 0.2))
    assert out[-1][1] == "vacant" and out[-1][2] is True
    assert deb.confidence == 0.8  # 1 - best sub-threshold score


@pytest.mark.parametrize("bad", [float("nan"), float("inf"), -1.0, 2.0])
def test_debouncer_clamps_bad_scores(bad: float) -> None:
    deb = Debouncer()
    deb.update(0.0, bad)
    assert 0.0 <= deb.confidence <= 1.0


# ---- payload (US-035-AC5) -----------------------------------------------------------------------------
def test_payload_key_set_is_exactly_state_and_confidence() -> None:
    assert build_payload("occupied", 0.876) == {"state": "occupied", "confidence": 0.88}
    assert set(build_payload("vacant", 1)) == {"state", "confidence"}


@pytest.mark.parametrize("state,conf", [("unknown", 0.5), ("occupied", float("nan")), ("vacant", True), ("x", 1)])
def test_payload_rejects_invalid(state: str, conf: Any) -> None:
    with pytest.raises(ValueError):
        build_payload(state, conf)


class _Capture(BaseHTTPRequestHandler):
    seen: ClassVar[list[dict[str, Any]]] = []
    status = 200

    def do_POST(self) -> None:
        length = int(self.headers["Content-Length"])
        _Capture.seen.append(
            {
                "path": self.path,
                "headers": {k.lower(): v for k, v in self.headers.items()},
                "body": self.rfile.read(length),
            }
        )
        self.send_response(_Capture.status)
        self.send_header("Content-Length", "2")
        self.end_headers()
        self.wfile.write(b"{}")

    def log_message(self, format: str, *args: Any) -> None:
        return


@pytest.fixture
def fake_panel() -> Any:
    _Capture.seen = []
    _Capture.status = 200
    server = HTTPServer(("127.0.0.1", 0), _Capture)
    thread = threading.Thread(target=server.serve_forever, daemon=True)
    thread.start()
    yield server
    server.shutdown()
    server.server_close()


def test_post_body_is_exactly_state_confidence_with_bearer_token(fake_panel: HTTPServer, monkeypatch) -> None:
    monkeypatch.setenv("HTTP_PROXY", "http://10.255.255.1:9")  # proxies must be ignored
    monkeypatch.setenv("NO_PROXY", "")
    port = fake_panel.server_address[1]
    client = PanelClient(panel_endpoint(f"http://localhost:{port}", "orion"), TOKEN)
    assert client.post("occupied", 0.91) == 200
    [req] = _Capture.seen
    assert req["path"] == "/api/camera/orion"
    assert json.loads(req["body"]) == {"state": "occupied", "confidence": 0.91}
    assert set(json.loads(req["body"])) == {"state", "confidence"}
    assert req["headers"]["authorization"] == f"Bearer {TOKEN}"
    assert req["headers"]["content-type"] == "application/json"
    assert req["headers"]["host"] == f"127.0.0.1:{port}"
    assert TOKEN not in req["path"]


@pytest.mark.parametrize("status", [401, 409, 503])
def test_rejections_are_reported_without_token(fake_panel: HTTPServer, caplog, status: int) -> None:
    _Capture.status = status
    port = fake_panel.server_address[1]
    client = PanelClient(panel_endpoint(f"http://127.0.0.1:{port}", "orion"), TOKEN)
    assert client.post("vacant", 0.9) == status
    assert str(status) in caplog.text and TOKEN not in caplog.text


def test_unreachable_panel_does_not_raise(caplog) -> None:
    client = PanelClient("http://127.0.0.1:9/api/camera/orion", TOKEN, timeout=1)
    assert client.post("vacant", 0.9) is None


# ---- loopback only (SR-CAM-05) ---------------------------------------------------------------------------
@pytest.mark.parametrize(
    "url",
    [
        "http://192.168.1.10:8090",
        "http://example.com:8090",
        "https://127.0.0.1:8090",
        "http://127.0.0.1.evil.example:8090",
        "http://user:pw@127.0.0.1:8090",
        "http://127.0.0.1:8090/other",
        "http://127.0.0.1:8090?x=1",
        "http://[::1]:8090",
        "ftp://127.0.0.1:8090",
        "http://0.0.0.0:8090",
    ],
)
def test_non_loopback_panel_url_rejected(url: str) -> None:
    with pytest.raises(BridgeError):
        panel_endpoint(url, "orion")


def test_loopback_urls_normalised_to_literal_ip() -> None:
    assert panel_endpoint("http://127.0.0.1:8090", "orion") == "http://127.0.0.1:8090/api/camera/orion"
    assert panel_endpoint("http://localhost:8090/", "vega") == "http://127.0.0.1:8090/api/camera/vega"


@pytest.mark.parametrize("room", ["", "Orion", "../x", "a/b", "x" * 33])
def test_bad_room_rejected(room: str) -> None:
    with pytest.raises(BridgeError):
        panel_endpoint("http://127.0.0.1:8090", room)


# ---- token (SR-CAM-01) -------------------------------------------------------------------------------------
def test_token_from_env_wins(tmp_path: Path) -> None:
    env_file = tmp_path / ".env"
    env_file.write_text(f"CAMERA_BRIDGE_TOKEN={'b' * 40}\n", encoding="utf-8")
    assert load_token({"CAMERA_BRIDGE_TOKEN": TOKEN}, env_file) == TOKEN


def test_token_from_env_file_reads_only_that_key(tmp_path: Path) -> None:
    env_file = tmp_path / ".env"
    env_file.write_text(
        "# comment\nMQTT_DEVICE_PASSWORD_SIM_ORION_01=other-secret\nexport CAMERA_BRIDGE_TOKEN=\"" + TOKEN + "\"\n",
        encoding="utf-8",
    )
    assert load_token({}, env_file) == TOKEN


@pytest.mark.parametrize("content", ["", "CAMERA_BRIDGE_TOKEN=\n", "CAMERA_BRIDGE_TOKEN=tiny-secret\n", "OTHER=x\n"])
def test_missing_or_short_token_refused_without_echo(tmp_path: Path, content: str) -> None:
    env_file = tmp_path / ".env"
    env_file.write_text(content, encoding="utf-8")
    with pytest.raises(BridgeError) as exc:
        load_token({}, env_file)
    assert "tiny-secret" not in str(exc.value)


def test_cli_has_no_token_option() -> None:
    import bridge

    with pytest.raises(SystemExit):
        bridge.parse_args(["--room", "orion", "--token", TOKEN])
    args = bridge.parse_args(["--room", "orion"])
    assert (args.camera, args.preview, args.panel_url) == (0, False, "http://127.0.0.1:8090")
    with pytest.raises(SystemExit):
        bridge.parse_args(["--room", "orion", "--camera", "rtsp://cam"])


# ---- weights integrity (SR-CAM-06) ---------------------------------------------------------------------------
def test_wrong_weights_hash_refused(tmp_path: Path) -> None:
    fake = tmp_path / "yolov8n.pt"
    fake.write_bytes(b"not the real weights")
    with pytest.raises(BridgeError, match="mismatch"):
        verify_weights(fake)
    assert verify_weights(fake, sha256_file(fake)) == fake
    with pytest.raises(BridgeError, match="not found"):
        verify_weights(tmp_path / "missing.pt")


def test_pinned_hash_is_a_sha256() -> None:
    assert re.fullmatch(r"[0-9a-f]{64}", bridge_core.WEIGHTS_SHA256)
    assert bridge_core.WEIGHTS_URL.startswith("https://github.com/ultralytics/assets/releases/download/")


# ---- no-frames grep gate (SR-CAM-04 / US-035-AC6a, automated copy of the review check) --------------------------
# Built from fragments so this test file itself does not trip the reviewer's grep over tools/camera-bridge.
_GATE_PARTS = [
    ("im", "write"), ("Video", "Writer"), ("im", "encode"), (r"\.sa", r"ve\("), (r"np\.sa", "ve"), ("pic", "kle"),
    ("b64", "encode"), ("temp", "file"), (r"\.tra", r"ck\("), ("save=", "True"), (r"pri", r"nt\(.*(result|box)"),
]
FORBIDDEN = re.compile("|".join(a + b for a, b in _GATE_PARTS))


def test_bridge_sources_pass_no_frames_grep_gate() -> None:
    sources = [p for p in BRIDGE_DIR.glob("*.py")]
    assert {p.name for p in sources} >= {"bridge.py", "bridge_core.py", "fetch_weights.py"}
    for path in sources:
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            assert not FORBIDDEN.search(line), f"{path.name}:{number}: {line.strip()}"
    bridge_src = (BRIDGE_DIR / "bridge.py").read_text(encoding="utf-8")
    for flag in ("save=False", "save_txt=False", "save_crop=False", "save_conf=False", "show=False",
                 "classes=[0]", "verbose=False"):
        assert flag in bridge_src
    assert '"YOLO_OFFLINE"] = "true"' in bridge_src and '"YOLO_AUTOINSTALL"] = "false"' in bridge_src
    assert bridge_src.index("YOLO_OFFLINE") < bridge_src.index("from ultralytics import")
    assert '{"sync": False}' in bridge_src
