"""FEAT-007 simulated Eco/Comfort indicator: mqtt:command@v1 §5 device obligations (design §8 S1-S8)."""

from __future__ import annotations

import json
import uuid
from datetime import UTC, datetime, timedelta
from typing import Any

import pytest

from spacepulse_simulator.device import SimulatedDevice
from spacepulse_simulator.indicator import DEDUP_SIZE, SimulatedIndicator, parse_utc
from spacepulse_simulator.panel import PanelApp
from spacepulse_simulator.payloads import ACK, COMMAND, STATUS, DeviceIdentity, PayloadFactory, topic
from spacepulse_simulator.runner import Runner

from .conftest import FIXTURE_DIR, FakeClient

# Between issuedAt (13:10:05) and expiresAt (13:10:25) of the first-attempt/retry fixtures.
NOW = datetime(2026, 11, 27, 13, 10, 6, 250000, tzinfo=UTC)
CMD_TOPIC = "spacepulse/v1/aau/devices/sim-orion-01/cmd"
ACK_TOPIC = "spacepulse/v1/aau/devices/sim-orion-01/ack"
STATUS_TOPIC = "spacepulse/v1/aau/devices/sim-orion-01/status"
FIRST = "mqtt-command-v1-valid-first-attempt.json"
RETRY = "mqtt-command-v1-valid-retry-same-commandid.json"
COMFORT = "mqtt-command-v1-valid-sim-comfort-rule.json"


def fixture_bytes(name: str) -> bytes:
    return (FIXTURE_DIR / name).read_bytes()


def fixture_json(name: str) -> dict[str, Any]:
    return json.loads(fixture_bytes(name))


def command(mode: str = "eco", *, device_id: str = "sim-orion-01", attempt: int = 1, **overrides: Any) -> bytes:
    body: dict[str, Any] = {
        "schemaVersion": "1.0",
        "commandId": str(uuid.uuid4()),
        "deviceId": device_id,
        "type": "setIndicatorMode",
        "params": {"mode": mode},
        "issuedAt": "2026-11-27T13:10:05.000Z",
        "expiresAt": "2026-11-27T13:10:25.000Z",
        "attempt": attempt,
        "trigger": "rule",
    }
    body.update(overrides)
    return json.dumps(body).encode("utf-8")


class WallClock:
    def __init__(self, now: datetime = NOW) -> None:
        self.now = now

    def __call__(self) -> datetime:
        return self.now


@pytest.fixture
def wall() -> WallClock:
    return WallClock()


@pytest.fixture
def device(config, validator, client_factory, wall) -> SimulatedDevice:
    dev_cfg = config.devices[0]
    assert dev_cfg.device_id == "sim-orion-01"
    factory = PayloadFactory(
        DeviceIdentity(
            dev_cfg.device_id, dev_cfg.room_id, config.software_version, dev_cfg.capabilities, config.scenario, 42
        ),
        config.heartbeat_seconds,
        config.telemetry_seconds,
        clock=wall,
    )
    dev = SimulatedDevice(dev_cfg, config, validator, client_factory, factory=factory)
    dev.start()
    return dev


@pytest.fixture
def client(device, clients) -> FakeClient:
    c: FakeClient = clients["sim-orion-01"]
    c.simulate_connect()
    return c


def acks(client: FakeClient) -> list[dict[str, Any]]:
    return [m.payload for m in client.published if m.topic == ACK_TOPIC]


def statuses(client: FakeClient) -> list[dict[str, Any]]:
    return [m.payload for m in client.published if m.topic == STATUS_TOPIC]


def send(client: FakeClient, raw: bytes) -> None:
    client.simulate_message(CMD_TOPIC, raw)


# ---- topics / validator ------------------------------------------------------------------------------
def test_ack_and_cmd_topics() -> None:
    assert topic("aau", "sim-orion-01", COMMAND) == CMD_TOPIC
    assert topic("aau", "sim-orion-01", ACK) == ACK_TOPIC


@pytest.mark.parametrize("path", sorted(FIXTURE_DIR.glob("mqtt-command-v1-valid-*.json")), ids=lambda p: p.name)
def test_valid_command_fixtures_pass_schema(validator, path) -> None:
    assert validator.errors(COMMAND, json.loads(path.read_text(encoding="utf-8"))) == []


@pytest.mark.parametrize(
    "name", ["mqtt-command-v1-invalid-c01-mode-off.json", "mqtt-command-v1-invalid-c02-type-setrelay.json"]
)
def test_schema_invalid_command_fixtures_fail(validator, name) -> None:
    assert validator.errors(COMMAND, fixture_json(name))


@pytest.mark.parametrize("path", sorted(FIXTURE_DIR.glob("mqtt-ack-v1-valid-*.json")), ids=lambda p: p.name)
def test_valid_ack_fixtures_pass_schema(validator, path) -> None:
    assert validator.errors(ACK, json.loads(path.read_text(encoding="utf-8"))) == []


def test_parse_utc_handles_nanoseconds() -> None:
    assert parse_utc("2026-11-27T13:10:05.123456789Z") == datetime(2026, 11, 27, 13, 10, 5, 123456, tzinfo=UTC)
    assert parse_utc("2026-11-27T13:10:05Z") == datetime(2026, 11, 27, 13, 10, 5, tzinfo=UTC)
    with pytest.raises(ValueError):
        parse_utc("2026-11-27T13:10:05+01:00")


# ---- S1/S2: boot comfort, subscribe before online ----------------------------------------------------
def test_boot_comfort_and_subscribe_before_online(device, client) -> None:
    assert device.indicator.mode == "comfort"
    assert client.subscriptions == [(CMD_TOPIC, 1)]
    assert client.calls.index("subscribe") < client.calls.index("publish")
    [online] = statuses(client)
    assert (online["reason"], online["indicatorMode"]) == ("connect", "comfort")


def test_resubscribes_on_every_connect(device, client) -> None:
    client.simulate_disconnect()
    client.simulate_connect()
    assert client.subscriptions == [(CMD_TOPIC, 1), (CMD_TOPIC, 1)]
    subscribe_positions = [i for i, c in enumerate(client.calls) if c == "subscribe"]
    publish_positions = [i for i, c in enumerate(client.calls) if c == "publish"]
    assert subscribe_positions[1] < publish_positions[1]  # second subscribe precedes second online/connect


# ---- S7: execute + ack completed + status change -------------------------------------------------------
def test_execute_acks_completed_then_status_change(device, client, validator) -> None:
    send(client, fixture_bytes(FIRST))
    assert device.indicator.mode == "eco"
    tail = client.published[-2:]
    ack, status = tail[0], tail[1]
    assert (ack.topic, ack.qos, ack.retain) == (ACK_TOPIC, 1, False)
    assert validator.errors(ACK, ack.payload) == []
    assert ack.payload["commandId"] == fixture_json(FIRST)["commandId"]
    assert (ack.payload["result"], ack.payload["indicatorMode"], ack.payload["attempt"]) == ("completed", "eco", 1)
    assert "reason" not in ack.payload and "duplicate" not in ack.payload
    assert ack.payload["source"] == "simulated" and ack.payload["deviceId"] == "sim-orion-01"
    assert set(ack.payload) == set(fixture_json("mqtt-ack-v1-valid-sim-completed.json"))
    assert (status.topic, status.qos, status.retain) == (STATUS_TOPIC, 1, True)
    assert validator.errors(STATUS, status.payload) == []
    assert (status.payload["state"], status.payload["reason"], status.payload["indicatorMode"]) == (
        "online",
        "change",
        "eco",
    )
    assert status.payload["sim"]["scenario"]  # simulated status stays labelled
    assert ack.payload["seq"] < status.payload["seq"]
    assert device.heartbeat() is True
    assert statuses(client)[-1]["indicatorMode"] == "eco"  # every later status reports the mode


def test_ack_published_without_waiting_for_puback(device, clients) -> None:
    """S3: the paho-thread handler must never block on ``wait_for_publish``."""
    from .conftest import FakeInfo

    infos: list[FakeInfo] = []
    client = clients["sim-orion-01"]
    original = client.publish

    def recording(topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> FakeInfo:
        info = original(topic, payload, qos, retain)
        infos.append(info)
        return info

    client.publish = recording  # type: ignore[method-assign]
    client.simulate_connect()
    send(client, fixture_bytes(FIRST))
    assert len(infos) == 3 and not any(info.waited for info in infos)


# ---- S6: dedup ------------------------------------------------------------------------------------------
def test_duplicate_republishes_stored_ack_without_reexecution(device, client, validator) -> None:
    send(client, fixture_bytes(FIRST))  # eco
    send(client, fixture_bytes(COMFORT))  # other command -> comfort
    assert device.indicator.mode == "comfort"
    before_status = len(statuses(client))
    first_ack = acks(client)[0]
    send(client, fixture_bytes(RETRY))  # same commandId as FIRST, attempt 2
    assert device.indicator.mode == "comfort"  # not executed again
    assert len(statuses(client)) == before_status  # no status change for a duplicate
    dup = acks(client)[-1]
    assert validator.errors(ACK, dup) == []
    assert dup["commandId"] == first_ack["commandId"]
    assert (dup["result"], dup["indicatorMode"], dup["attempt"], dup["duplicate"]) == ("completed", "eco", 2, True)
    assert dup["messageId"] != first_ack["messageId"] and dup["seq"] > first_ack["seq"]


def test_duplicate_of_rejected_command_repeats_rejection(device, client) -> None:
    raw = fixture_bytes("mqtt-command-v1-invalid-c03-wrong-device.json")
    send(client, raw)
    send(client, raw)
    first, second = acks(client)
    assert (first["result"], first["reason"]) == ("rejected", "wrong_device")
    assert (second["result"], second["reason"], second["duplicate"]) == ("rejected", "wrong_device", True)


def test_ring_buffer_evicts_oldest_after_16(device, client) -> None:
    ids = []
    for i in range(DEDUP_SIZE + 1):
        cid = str(uuid.uuid4())
        ids.append(cid)
        send(client, command("eco" if i % 2 == 0 else "comfort", commandId=cid))
    assert len(device.indicator.known_command_ids()) == DEDUP_SIZE
    assert ids[0] not in device.indicator.known_command_ids()
    # 2nd command is still known -> duplicate; 1st was evicted -> executed again
    send(client, command("comfort", commandId=ids[1]))
    assert acks(client)[-1].get("duplicate") is True
    send(client, command("eco", commandId=ids[0]))
    assert acks(client)[-1].get("duplicate") is None and acks(client)[-1]["result"] == "completed"


# ---- S5: validation, expiry --------------------------------------------------------------------------------
def test_expired_command_not_executed(device, client, validator) -> None:
    send(client, fixture_bytes("mqtt-command-v1-invalid-c04-expired.json"))
    [ack] = acks(client)
    assert validator.errors(ACK, ack) == []
    assert (ack["result"], ack["reason"], ack["indicatorMode"]) == ("expired", "expired", "comfort")
    assert device.indicator.mode == "comfort"
    assert [s["reason"] for s in statuses(client)] == ["connect"]  # no status change


def test_retry_after_expiry_of_completed_command_is_duplicate_not_expired(device, client, wall) -> None:
    send(client, fixture_bytes(FIRST))
    wall.now = NOW + timedelta(minutes=5)
    send(client, fixture_bytes(RETRY))
    assert (acks(client)[-1]["result"], acks(client)[-1]["duplicate"]) == ("completed", True)


@pytest.mark.parametrize(
    "name", ["mqtt-command-v1-invalid-c01-mode-off.json", "mqtt-command-v1-invalid-c02-type-setrelay.json"]
)
def test_schema_invalid_command_rejected(device, client, validator, name) -> None:
    send(client, fixture_bytes(name))
    [ack] = acks(client)
    assert validator.errors(ACK, ack) == []
    assert (ack["result"], ack["reason"], ack["attempt"]) == ("rejected", "invalid_command", 1)
    assert ack["commandId"] == fixture_json(name)["commandId"]
    assert device.indicator.mode == "comfort"


def test_wrong_device_rejected(device, client, validator) -> None:
    send(client, fixture_bytes("mqtt-command-v1-invalid-c03-wrong-device.json"))
    [ack] = acks(client)
    assert validator.errors(ACK, ack) == []
    assert (ack["result"], ack["reason"]) == ("rejected", "wrong_device")
    assert ack["deviceId"] == "sim-orion-01"  # the ack always names the receiving device
    assert device.indicator.mode == "comfort"


def test_physical_device_command_rejected_as_wrong_device(device, client) -> None:
    send(client, fixture_bytes("mqtt-command-v1-valid-resync-comfort-physical.json"))
    assert (acks(client)[0]["result"], acks(client)[0]["reason"]) == ("rejected", "wrong_device")


def test_non_json_dropped_and_counted(device, client) -> None:
    published = len(client.published)
    send(client, fixture_bytes("mqtt-command-v1-invalid-c05-non-json.txt"))
    assert len(client.published) == published
    assert device.indicator.dropped == 1


@pytest.mark.parametrize(
    "raw",
    [
        b'{"commandId":"not-a-uuid","params":{"mode":"eco"}}',
        b"[1,2,3]",
        b"\xff\xfe",
        b'{"pad":"' + b"x" * 1100 + b'"}',
    ],
)
def test_unattributable_command_dropped(device, client, raw) -> None:
    published = len(client.published)
    send(client, raw)
    assert len(client.published) == published and device.indicator.dropped == 1


def test_invalid_attempt_acked_as_attempt_1(device, client, validator) -> None:
    send(client, command(attempt=7))
    [ack] = acks(client)
    assert (ack["result"], ack["reason"], ack["attempt"]) == ("rejected", "invalid_command", 1)
    assert validator.errors(ACK, ack) == []


def test_invalid_command_keeps_attempt_when_in_range(device, client) -> None:
    send(client, command("off", attempt=3))
    assert acks(client)[0]["attempt"] == 3


def test_expires_not_after_issued_rejected(device, client) -> None:
    send(client, command(expiresAt="2026-11-27T13:10:05.000Z"))
    assert (acks(client)[0]["result"], acks(client)[0]["reason"]) == ("rejected", "invalid_command")
    assert device.indicator.mode == "comfort"


def test_retained_or_foreign_topic_ignored(device, client) -> None:
    published = len(client.published)
    client.simulate_message(CMD_TOPIC, fixture_bytes(FIRST), retain=True)
    client.simulate_message("spacepulse/v1/aau/devices/sim-vega-01/cmd", fixture_bytes(FIRST))
    assert len(client.published) == published and device.indicator.mode == "comfort"
    assert device.indicator.known_command_ids() == ()


# ---- S4: offline ----------------------------------------------------------------------------------------------
@pytest.mark.parametrize("mode", ["graceful", "silent"])
def test_offline_device_neither_executes_nor_acks(device, client, mode) -> None:
    device.go_offline(mode)
    published = len(client.published)
    send(client, fixture_bytes(FIRST))
    assert len(client.published) == published
    assert device.indicator.mode == "comfort"
    assert device.indicator.known_command_ids() == ()  # no dedup entry
    device.go_online()
    if mode == "graceful":
        client.simulate_connect()
    send(client, fixture_bytes(RETRY))  # first copy was never handled -> executes now, not a duplicate
    ack = acks(client)[-1]
    assert ack["result"] == "completed" and "duplicate" not in ack and device.indicator.mode == "eco"


def test_reboot_boots_comfort_and_forgets_commands(device, client) -> None:
    send(client, fixture_bytes(FIRST))
    device.go_offline("graceful")
    device.go_online(reboot=True)
    client.simulate_connect()
    assert device.indicator.mode == "comfort"
    assert statuses(client)[-1]["indicatorMode"] == "comfort"
    assert device.indicator.known_command_ids() == ()


def test_exception_in_handler_does_not_escape(device, client, monkeypatch) -> None:
    def boom(raw: bytes) -> None:
        raise RuntimeError("boom")

    monkeypatch.setattr(device.indicator, "handle", boom)
    send(client, fixture_bytes(FIRST))  # must not raise on the paho thread


def test_indicator_unit_without_mqtt(validator, wall) -> None:
    indicator = SimulatedIndicator("sim-orion-01", validator, wall)
    decision = indicator.handle(fixture_bytes(FIRST))
    assert decision is not None and decision.executed and indicator.mode == "eco"
    repeat = indicator.handle(fixture_bytes(RETRY))
    assert repeat is not None and repeat.duplicate and not repeat.executed and repeat.attempt == 2


# ---- S8: panel ---------------------------------------------------------------------------------------------------
@pytest.fixture
def manual(config, validator, client_factory, clients):
    runner = Runner(config, client_factory, validator)
    assert runner.store is not None
    runner.start()
    for c in clients.values():
        c.simulate_connect()
    return runner, runner.store


def _fresh_command(mode: str) -> bytes:
    now = datetime.now(UTC)
    return command(
        mode,
        issuedAt=now.strftime("%Y-%m-%dT%H:%M:%S.000Z"),
        expiresAt=(now + timedelta(seconds=20)).strftime("%Y-%m-%dT%H:%M:%S.000Z"),
    )


def test_panel_dto_exposes_indicator(manual, clients) -> None:
    _runner, store = manual
    assert {r["indicator"] for r in store.snapshot()} == {"comfort"}
    clients["sim-orion-01"].simulate_message(CMD_TOPIC, _fresh_command("eco"))
    rooms = {r["roomId"]: r["indicator"] for r in store.snapshot()}
    assert rooms["orion"] == "eco" and rooms["vega"] == "comfort"
    app = PanelApp(store, None, static={"panel_index.html": b"", "panel.js": b"", "panel.css": b""})
    response = app.handle("GET", "/api/rooms", {"Host": "127.0.0.1:8090"}, lambda n: b"")
    body = json.loads(response.body)
    assert body["simulated"] is True
    assert next(r for r in body["rooms"] if r["roomId"] == "orion")["indicator"] == "eco"


def test_indicator_readout_does_not_trigger_telemetry(manual) -> None:
    _runner, store = manual
    store.changed.clear()
    store.record_indicator("orion", "eco")
    assert not store.changed.is_set()
    with pytest.raises(ValueError):
        store.record_indicator("orion", "off")


def test_panel_offline_request_blocks_commands_immediately(manual, clients) -> None:
    runner, store = manual
    store.update("orion", {"device": "offline_silent"})  # main loop has not applied it yet
    client = clients["sim-orion-01"]
    published = len(client.published)
    client.simulate_message(CMD_TOPIC, _fresh_command("eco"))
    assert len(client.published) == published
    assert runner.devices[0].indicator.mode == "comfort"
    assert store.room_snapshot("orion")["indicator"] == "comfort"


def test_panel_js_renders_indicator_line() -> None:
    from importlib import resources

    js = resources.files("spacepulse_simulator").joinpath("panel.js").read_text(encoding="utf-8")
    assert '"Indicator: "' in js and "(SIMULATED)" in js and "textContent" in js
