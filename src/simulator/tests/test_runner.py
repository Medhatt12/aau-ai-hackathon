from __future__ import annotations

import dataclasses
import threading

from spacepulse_simulator.device import KEEPALIVE_SECONDS
from spacepulse_simulator.health import is_healthy
from spacepulse_simulator.payloads import STATUS, TELEMETRY
from spacepulse_simulator.runner import Runner

from .conftest import DEVICE_IDS


def _status_topic(d: str) -> str:
    return f"spacepulse/v1/aau/devices/{d}/status"


def test_one_client_per_device_with_lwt_before_connect(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    assert sorted(clients) == sorted(DEVICE_IDS)
    for device_id, client in clients.items():
        assert client.calls.index("will_set") < client.calls.index("connect_async")
        assert client.calls.index("username_pw_set") < client.calls.index("connect_async")
        assert client.calls[-1] == "loop_start"
        assert client.credentials == (device_id, "test-only-not-a-secret")
        assert client.reconnect_delay == (1, 30)
        assert client.connect_args == ("localhost", 1883, KEEPALIVE_SECONDS)
        will = client.will
        assert will is not None
        assert (will.topic, will.qos, will.retain) == (_status_topic(device_id), 1, True)
        assert (will.payload["state"], will.payload["reason"], will.payload["seq"]) == ("offline", "lwt", 0)
        assert validator.errors(STATUS, will.payload) == []
        assert client.published == []  # nothing before CONNACK


def test_retained_online_on_connect(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    for device_id, client in clients.items():
        client.simulate_connect()
        assert len(client.published) == 1
        msg = client.published[0]
        assert (msg.topic, msg.qos, msg.retain) == (_status_topic(device_id), 1, True)
        assert (msg.payload["state"], msg.payload["reason"], msg.payload["seq"]) == ("online", "connect", 1)
        assert msg.payload["bootId"] == client.will.payload["bootId"]
        assert validator.errors(STATUS, msg.payload) == []


def test_refused_connect_publishes_nothing(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    client = clients["sim-orion-01"]
    client.simulate_connect(failure=True)
    assert client.published == []
    assert runner.devices[0].heartbeat() is False


def test_heartbeat_and_telemetry_rounds(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    for client in clients.values():
        client.simulate_connect()
    for _ in range(3):
        assert runner.telemetry_round() == 6
        assert runner.heartbeat_round() is True
    assert config.health_file.exists()
    for device_id, client in clients.items():
        seqs = [m.payload["seq"] for m in client.published]
        assert seqs == list(range(1, 8))
        for m in client.published:
            kind = STATUS if m.topic.endswith("/status") else TELEMETRY
            assert m.topic == f"spacepulse/v1/aau/devices/{device_id}/{kind}"
            assert m.qos == 1
            assert m.retain is (kind == STATUS)
            assert validator.errors(kind, m.payload) == []
        heartbeats = [m.payload for m in client.published if m.payload.get("reason") == "heartbeat"]
        assert len(heartbeats) == 3 and all(h["heartbeatIntervalSec"] == 5 for h in heartbeats)


def test_health_not_touched_when_a_device_is_disconnected(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    for device_id, client in clients.items():
        if device_id != "sim-vega-01":
            client.simulate_connect()
    assert runner.heartbeat_round() is False
    assert not config.health_file.exists()


def test_publish_error_rc_fails_round(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    for client in clients.values():
        client.simulate_connect()
    clients["sim-lyra-01"].publish_rc = 4  # MQTT_ERR_NO_CONN
    assert runner.heartbeat_round() is False


def test_disconnect_then_reconnect_continues_seq(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    client = clients["sim-orion-01"]
    client.simulate_connect()
    client.simulate_disconnect()
    assert runner.devices[0].telemetry() is False
    client.simulate_connect()
    seqs = [m.payload["seq"] for m in client.published]
    assert seqs == [1, 2]
    assert [m.payload["reason"] for m in client.published] == ["connect", "connect"]


def test_seq_monotonic_on_wire_when_connect_callback_races_heartbeat(config, validator, clients) -> None:
    """CR-08: a connect callback (paho network thread) firing while the main loop is inside a
    heartbeat publish must not put a higher ``seq`` on the wire before the lower one."""
    from .conftest import FakeClient, FakeInfo

    racers: list[threading.Thread] = []

    class RacingClient(FakeClient):
        race = False

        def publish(self, topic: str, payload: object = None, qos: int = 0, retain: bool = False) -> FakeInfo:
            if self.race:
                self.race = False
                racer = threading.Thread(target=self.simulate_connect)
                racers.append(racer)
                racer.start()
                racer.join(timeout=0.3)  # without the device lock the racer publishes first
            return super().publish(topic, payload, qos, retain)

    def factory(device_id: str) -> RacingClient:
        client = RacingClient(device_id)
        clients[device_id] = client
        return client

    runner = Runner(config, factory, validator)
    runner.start()
    client = clients["sim-orion-01"]
    client.simulate_connect()
    client.race = True  # type: ignore[attr-defined]
    assert runner.devices[0].heartbeat() is True
    for racer in racers:
        racer.join(timeout=5)
        assert not racer.is_alive()
    seqs = [m.payload["seq"] for m in client.published]
    assert seqs == [1, 2, 3]
    assert [m.payload["reason"] for m in client.published] == ["connect", "heartbeat", "connect"]


def test_shutdown_publishes_retained_offline_then_disconnects(config, validator, client_factory, clients) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    for client in clients.values():
        client.simulate_connect()
    runner.heartbeat_round()
    runner.shutdown()
    for device_id, client in clients.items():
        last = client.published[-1]
        assert (last.topic, last.qos, last.retain) == (_status_topic(device_id), 1, True)
        assert (last.payload["state"], last.payload["reason"]) == ("offline", "shutdown")
        assert last.payload["seq"] == 3
        assert validator.errors(STATUS, last.payload) == []
        tail = client.calls[-3:]
        assert tail == ["publish", "disconnect", "loop_stop"]


def test_invalid_payload_is_skipped(config, validator, client_factory, clients, caplog) -> None:
    runner = Runner(config, client_factory, validator)
    runner.start()
    device = runner.devices[0]
    clients["sim-orion-01"].simulate_connect()
    device.factory.identity = dataclasses.replace(device.factory.identity, room_id="Not Valid!")
    assert device.heartbeat() is False
    assert len(clients["sim-orion-01"].published) == 1  # only the earlier valid connect status
    assert "failed schema" in caplog.text


def test_run_loop_stops_and_shuts_down(config, validator, client_factory, clients) -> None:
    stop = threading.Event()
    runner = Runner(config, client_factory, validator)
    original_start = runner.start

    def start_and_connect() -> None:
        original_start()
        for client in clients.values():
            client.simulate_connect()

    runner.start = start_and_connect  # type: ignore[method-assign]
    stop.set()
    runner.run(stop)
    for client in clients.values():
        assert client.published[-1].payload["reason"] == "shutdown"
        assert client.calls[-1] == "loop_stop"


def test_logs_never_contain_password(config, validator, client_factory, clients, caplog) -> None:
    caplog.set_level("DEBUG")
    runner = Runner(config, client_factory, validator)
    runner.start()
    for client in clients.values():
        client.simulate_connect()
    runner.heartbeat_round()
    runner.shutdown()
    assert "test-only-not-a-secret" not in caplog.text


def test_health_by_file_age(tmp_path) -> None:
    path = tmp_path / "hb"
    assert is_healthy(path) is False  # missing
    path.touch()
    mtime = path.stat().st_mtime
    assert is_healthy(path, now=mtime + 5) is True
    assert is_healthy(path, now=mtime + 29.9) is True
    assert is_healthy(path, now=mtime + 30) is False
    assert is_healthy(path, now=mtime + 120) is False


def test_health_main_exit_codes(tmp_path, monkeypatch) -> None:
    import os

    from spacepulse_simulator import health

    path = tmp_path / "hb"
    monkeypatch.setenv("SIM_HEALTH_FILE", str(path))
    assert health.main() == 1
    path.touch()
    assert health.main() == 0
    old = path.stat().st_mtime - 60
    os.utime(path, (old, old))
    assert health.main() == 1
