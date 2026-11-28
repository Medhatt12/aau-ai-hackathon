"""FEAT-014 manual mode: defaults, publish-on-change, camera fail-safe, offline modes, schema validity."""

from __future__ import annotations

import itertools
import json
import threading
import time
from typing import Any

import pytest

from spacepulse_simulator.config import ConfigError, load_config
from spacepulse_simulator.panel import PanelApp
from spacepulse_simulator.panel_state import CAMERA_TIMEOUT_SECONDS, PanelStore
from spacepulse_simulator.payloads import STATUS, TELEMETRY
from spacepulse_simulator.runner import MANUAL_OFFLINE_PUBACK_SECONDS, Runner

from .conftest import DEVICE_IDS, FakeClient, base_env

TOKEN = "Zq8vN3kT7wLp2Rx9Hc4Jm6Ys1Bd5Gf0Ae"  # test-only


class Clock:
    def __init__(self) -> None:
        self.t = 100.0

    def __call__(self) -> float:
        return self.t


def telemetry(client: FakeClient) -> list[dict[str, Any]]:
    return [m.payload for m in client.published if m.topic.endswith("/telemetry")]


def statuses(client: FakeClient) -> list[dict[str, Any]]:
    return [m.payload for m in client.published if m.topic.endswith("/status")]


@pytest.fixture
def clock() -> Clock:
    return Clock()


@pytest.fixture
def manual(config, validator, client_factory, clients, clock) -> tuple[Runner, PanelStore]:
    runner = Runner(config, client_factory, validator, monotonic=clock)
    assert runner.store is not None
    runner.start()
    for client in clients.values():
        client.simulate_connect()
    runner.tick(clock.t)  # first round: publishes the default state of every room
    return runner, runner.store


# ---- mode selection (ARCH-DEC-ITER03-1, US-036-AC1/AC2) -------------------------------------------
def test_default_is_manual_mode(config) -> None:
    assert config.mode == "manual" and config.manual


def test_sim_scenario_selects_scripted_mode_even_with_sim_mode_manual(tmp_path, validator, client_factory) -> None:
    cfg = load_config(base_env(SIM_SCENARIO="ghost-booking", SIM_MODE="manual"))
    assert cfg.mode == "scenario" and cfg.script is not None
    runner = Runner(cfg, client_factory, validator)
    assert runner.store is None and runner.player is not None
    assert all(d.factory.identity.scenario == "ghost-booking" for d in runner.devices)


def test_sim_mode_scenario_keeps_legacy_random_walk(validator, client_factory) -> None:
    cfg = load_config(base_env(SIM_MODE="scenario"))
    runner = Runner(cfg, client_factory, validator)
    assert cfg.mode == "scenario" and runner.store is None and runner.player is None


@pytest.mark.parametrize("value", ["panel", "auto", "scripted"])
def test_invalid_sim_mode_rejected(value: str) -> None:
    with pytest.raises(ConfigError, match="SIM_MODE"):
        load_config(base_env(SIM_MODE=value))


def test_manual_mode_ignores_script_of_sim_config(tmp_path, validator, client_factory) -> None:
    path = tmp_path / "s.json"
    path.write_text(
        '{"scenario":"x","devices":[{"deviceId":"sim-orion-01","roomId":"orion"}],'
        '"script":{"durationSeconds":10,"steps":[{"at":1,"room":"orion","action":"occupancy","state":"occupied"}]}}',
        encoding="utf-8",
    )
    cfg = load_config(base_env(SIM_CONFIG=str(path)))
    runner = Runner(cfg, client_factory, validator)
    assert cfg.manual and runner.player is None and runner.store is not None


# ---- defaults (PO-DEC-ITER03-5, US-036-AC1) ------------------------------------------------------------
def test_manual_defaults_and_first_publish(manual, clients, validator) -> None:
    _runner, store = manual
    rooms = store.snapshot()
    assert [r["deviceId"] for r in rooms] == DEVICE_IDS
    for room in rooms:
        assert (room["source"], room["occupancy"], room["noiseEnabled"], room["noiseDbA"], room["device"]) == (
            "manual",
            "vacant",
            True,
            35.0,
            "online",
        )
        assert room["camera"] is None
    for device_id, client in clients.items():
        online = statuses(client)[0]
        assert online["sim"]["scenario"] == "manual-panel" and online["source"] == "simulated"
        assert validator.errors(STATUS, online) == []
        [tel] = telemetry(client)
        assert validator.errors(TELEMETRY, tel) == []
        assert tel["occupancy"] == {"state": "vacant", "confidence": 0.95}
        assert tel["sound"] == {"levelDbA": 35.0, "windowSec": 10, "calibrated": False}
        assert "item" not in tel  # no panel control => no invented signal
        assert tel["deviceId"] == device_id and tel["source"] == "simulated"


def test_readout_tracks_last_published(manual, clients) -> None:
    _, store = manual
    tel = telemetry(clients["sim-orion-01"])[-1]
    last = store.snapshot()[0]["last"]
    assert last == {
        "state": "vacant",
        "confidence": 0.95,
        "levelDbA": 35.0,
        "seq": tel["seq"],
        "publishedAt": tel["deviceTime"],
    }


# ---- publish on change (US-032-AC3/AC4) --------------------------------------------------------------------
def test_change_publishes_on_next_round_only_for_that_room(manual, clients, clock) -> None:
    runner, store = manual
    counts = {d: len(telemetry(c)) for d, c in clients.items()}
    clock.t += 0.2
    runner.tick(clock.t)
    assert {d: len(telemetry(c)) for d, c in clients.items()} == counts  # nothing changed => nothing extra
    store.update("orion", {"occupancy": "occupied"})
    clock.t += 0.1
    runner.tick(clock.t)
    orion = telemetry(clients["sim-orion-01"])
    assert len(orion) == counts["sim-orion-01"] + 1
    assert orion[-1]["occupancy"] == {"state": "occupied", "confidence": 0.95}
    assert all(len(telemetry(c)) == counts[d] for d, c in clients.items() if d != "sim-orion-01")


def test_tick_wakes_at_least_every_second_in_manual_mode(manual, clock) -> None:
    runner, _ = manual
    assert runner.tick(clock.t) <= clock.t + 1.0


def test_periodic_heartbeat_and_telemetry_within_ten_seconds(manual, clients, clock) -> None:
    runner, _ = manual
    start = len(clients["sim-vega-01"].published)
    for _ in range(11):
        clock.t += 1.0
        runner.tick(clock.t)
    new = clients["sim-vega-01"].published[start:]
    assert sum(1 for m in new if m.payload.get("reason") == "heartbeat") >= 2
    assert sum(1 for m in new if m.topic.endswith("/telemetry")) >= 2


def test_noise_off_omits_sound_and_slider_value_is_published(manual, clients, clock, validator) -> None:
    runner, store = manual
    store.update("lyra", {"noiseDbA": 72.5})
    runner.tick(clock.t)
    assert telemetry(clients["sim-lyra-01"])[-1]["sound"]["levelDbA"] == 72.5
    store.update("lyra", {"noiseEnabled": False})
    runner.tick(clock.t)
    tel = telemetry(clients["sim-lyra-01"])[-1]
    assert "sound" not in tel and tel["occupancy"]["state"] == "vacant"
    assert validator.errors(TELEMETRY, tel) == []
    assert store.snapshot()[2]["last"]["levelDbA"] is None


def test_real_run_loop_publishes_change_within_one_second(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    original_start = runner.start

    def start_and_connect() -> None:
        original_start()
        for client in clients.values():
            client.simulate_connect()

    runner.start = start_and_connect  # type: ignore[method-assign]
    stop = threading.Event()
    thread = threading.Thread(target=runner.run, args=(stop,), daemon=True)
    thread.start()
    try:
        deadline = time.monotonic() + 3
        while not telemetry(clients.get("sim-nova-01") or FakeClient("x")) and time.monotonic() < deadline:
            time.sleep(0.01)
        assert runner.store is not None
        changed_at = time.monotonic()
        runner.store.update("nova", {"occupancy": "occupied"})
        while time.monotonic() - changed_at < 2:
            if any(t["occupancy"]["state"] == "occupied" for t in telemetry(clients["sim-nova-01"])):
                break
            time.sleep(0.005)
        assert time.monotonic() - changed_at <= 1.0
    finally:
        stop.set()
        thread.join(timeout=5)
    assert not thread.is_alive()


# ---- camera fail-safe (SR-CAM-03, US-035-AC2/AC3) -----------------------------------------------------------
def test_camera_mode_unknown_until_first_post_then_timeout(manual, clients, clock) -> None:
    runner, store = manual
    app = PanelApp(store, TOKEN, monotonic=clock)

    def post(state: str, token: str = TOKEN) -> int:
        body = json.dumps({"state": state, "confidence": 0.8}).encode()
        headers = {
            "Host": "127.0.0.1:8090",
            "Content-Type": "application/json",
            "Content-Length": str(len(body)),
            "Authorization": f"Bearer {token}",
        }
        return app.handle("POST", "/api/camera/orion", headers, lambda n: body[:n]).status

    orion = clients["sim-orion-01"]
    store.update("orion", {"source": "camera"})
    runner.tick(clock.t)
    assert telemetry(orion)[-1]["occupancy"] == {"state": "unknown", "confidence": 0.0}

    assert post("vacant") == 200
    runner.tick(clock.t)
    assert telemetry(orion)[-1]["occupancy"] == {"state": "vacant", "confidence": 0.8}

    clock.t += CAMERA_TIMEOUT_SECONDS
    runner.tick(clock.t)
    assert telemetry(orion)[-1]["occupancy"]["state"] == "vacant"  # exactly 15 s: still fresh
    clock.t += 1.0  # 16 s of silence
    assert post("vacant", token="Bearer-wrong" + TOKEN) == 401  # rejected POSTs never refresh the heartbeat
    runner.tick(clock.t)
    assert telemetry(orion)[-1]["occupancy"] == {"state": "unknown", "confidence": 0.0}
    clock.t += 30
    runner.tick(clock.t)
    assert all(t["occupancy"]["state"] == "unknown" for t in telemetry(orion)[-2:])  # silence never => vacant

    store.update("orion", {"source": "manual"})
    runner.tick(clock.t)
    assert telemetry(orion)[-1]["occupancy"] == {"state": "vacant", "confidence": 0.95}  # manual value restored


def test_switching_back_to_camera_starts_unknown_again(manual, clients, clock) -> None:
    runner, store = manual
    store.update("vega", {"source": "camera"})
    assert store.camera_signal("vega", "occupied", 0.9) is True
    store.update("vega", {"source": "manual"})
    store.update("vega", {"source": "camera"})
    runner.tick(clock.t)
    assert telemetry(clients["sim-vega-01"])[-1]["occupancy"]["state"] == "unknown"


def test_camera_signal_on_manual_room_publishes_nothing(manual, clients, clock) -> None:
    runner, store = manual
    before = len(clients["sim-orion-01"].published)
    assert store.camera_signal("orion", "occupied", 0.9) is False
    runner.tick(clock.t)
    assert len(clients["sim-orion-01"].published) == before


# ---- offline modes (US-032-AC5, ARCH-DEC-ITER03-3) ------------------------------------------------------------
def test_offline_graceful_then_online_same_boot_seq_continues(manual, clients, clock, validator) -> None:
    runner, store = manual
    client = clients["sim-polaris-01"]
    boot = statuses(client)[0]["bootId"]
    store.update("polaris", {"device": "offline_graceful"})
    runner.tick(clock.t)
    last = client.published[-1]
    assert (last.payload["state"], last.payload["reason"], last.retain) == ("offline", "shutdown", True)
    assert client.calls[-2:] == ["disconnect", "loop_stop"]
    count = len(client.published)
    for _ in range(12):
        clock.t += 1.0
        runner.tick(clock.t)
    assert len(client.published) == count  # nothing at all while offline
    assert runner.heartbeat_round() is True  # offline device excluded from health

    store.update("polaris", {"device": "online", "occupancy": "occupied"})
    runner.tick(clock.t)
    assert client.calls[-2:] == ["connect_async", "loop_start"]
    client.simulate_connect()
    clock.t += 1.0
    runner.tick(clock.t)
    new = [m.payload for m in client.published[count:]]
    assert new[0]["reason"] == "connect"
    assert any(p.get("occupancy", {}).get("state") == "occupied" for p in new)
    seqs = [m.payload["seq"] for m in client.published]
    assert seqs == sorted(seqs) and len(set(seqs)) == len(seqs)
    assert {m.payload["bootId"] for m in client.published} == {boot}
    for m in client.published:
        assert validator.errors(STATUS if m.topic.endswith("/status") else TELEMETRY, m.payload) == []


def test_panel_offline_uses_short_puback_wait(manual, clock, monkeypatch) -> None:
    """REV-FEAT-014 F04: the main loop waits at most 0.5 s for the graceful offline PUBACK."""
    runner, store = manual
    device = next(d for d in runner.devices if d.device.room_id == "polaris")
    seen: list[tuple[str, float]] = []
    original = device.go_offline

    def spy(mode: str = "graceful", timeout: float = 2.0) -> None:
        seen.append((mode, timeout))
        original(mode, timeout)

    monkeypatch.setattr(device, "go_offline", spy)
    store.update("polaris", {"device": "offline_graceful"})
    runner.tick(clock.t)
    assert seen == [("graceful", MANUAL_OFFLINE_PUBACK_SECONDS)] and MANUAL_OFFLINE_PUBACK_SECONDS == 0.5


def test_offline_silent_publishes_nothing_keeps_session(manual, clients, clock) -> None:
    runner, store = manual
    client = clients["sim-cygnus-01"]
    store.update("cygnus", {"device": "offline_silent"})
    runner.tick(clock.t)
    count = len(client.published)
    store.update("cygnus", {"occupancy": "occupied"})  # panel edits while silent are not published
    for _ in range(12):
        clock.t += 1.0
        runner.tick(clock.t)
    assert len(client.published) == count
    assert "disconnect" not in client.calls
    store.update("cygnus", {"device": "online"})
    runner.tick(clock.t)
    new = [m.payload for m in client.published[count:]]
    assert new[0]["reason"] == "heartbeat" and new[1]["occupancy"]["state"] == "occupied"
    seqs = [m.payload["seq"] for m in client.published]
    assert seqs == list(range(1, len(seqs) + 1))


def test_switch_between_offline_modes(manual, clients, clock) -> None:
    runner, store = manual
    client = clients["sim-lyra-01"]
    store.update("lyra", {"device": "offline_silent"})
    runner.tick(clock.t)
    store.update("lyra", {"device": "offline_graceful"})
    runner.tick(clock.t)
    assert client.published[-1].payload["reason"] == "shutdown"
    assert runner.devices[2].script_offline


# ---- robustness (SR-PNL-07) ---------------------------------------------------------------------------------
def test_room_failure_does_not_stop_heartbeats(manual, clients, clock, monkeypatch) -> None:
    runner, store = manual
    original = store.signature

    def broken(room_id: str) -> Any:
        if room_id == "orion":
            raise RuntimeError("boom")
        return original(room_id)

    monkeypatch.setattr(store, "signature", broken)
    store.update("vega", {"occupancy": "occupied"})
    before = len(statuses(clients["sim-orion-01"]))
    for _ in range(6):
        clock.t += 1.0
        runner.tick(clock.t)
    assert len(statuses(clients["sim-orion-01"])) > before
    assert telemetry(clients["sim-vega-01"])[-1]["occupancy"]["state"] == "occupied"


# ---- US-032-AC6: every panel combination is contract-valid ------------------------------------------------------
def test_every_control_combination_is_schema_valid(manual, clients, clock, validator) -> None:
    runner, store = manual
    client = clients["sim-orion-01"]
    combos = itertools.product(
        ["manual", "camera"],
        ["occupied", "vacant", "unknown"],
        [True, False],
        [20.0, 35.0, 130.0],
        [None, ("occupied", 0.0), ("vacant", 1.0)],
    )
    for source, occupancy, noise_on, level, cam in combos:
        store.update("orion", {"source": source, "occupancy": occupancy, "noiseEnabled": noise_on, "noiseDbA": level})
        if cam is not None and source == "camera":
            store.camera_signal("orion", *cam)
        runner.tick(clock.t)
    for device_state in ["offline_graceful", "online", "offline_silent", "online"]:
        store.update("orion", {"device": device_state})
        runner.tick(clock.t)
        if device_state == "online" and not runner.devices[0].connected.is_set():
            client.simulate_connect()
    assert len(telemetry(client)) > 50
    allowed_body = {"occupancy", "sound"}
    for m in client.published:
        kind = STATUS if m.topic.endswith("/status") else TELEMETRY
        assert validator.errors(kind, m.payload) == [], m.payload
        assert m.payload["deviceId"] == "sim-orion-01" and m.payload["source"] == "simulated"
        if kind == TELEMETRY:
            body = set(m.payload) & {"occupancy", "sound", "item"}
            assert "occupancy" in body and body <= allowed_body
    assert client.credentials == ("sim-orion-01", "test-only-not-a-secret")
