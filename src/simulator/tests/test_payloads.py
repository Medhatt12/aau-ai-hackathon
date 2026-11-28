from __future__ import annotations

import json
from datetime import UTC, datetime

import pytest

from spacepulse_simulator.payloads import (
    STATUS,
    TELEMETRY,
    DeviceIdentity,
    PayloadFactory,
    SchemaValidator,
    topic,
    utc_now_iso,
)
from spacepulse_simulator.sensors import SensorModel

from .conftest import DEVICE_IDS, FIXTURE_DIR

STATUS_VALID = sorted(FIXTURE_DIR.glob("mqtt-status-v1-valid-*.json"))
TELEMETRY_VALID = sorted(FIXTURE_DIR.glob("mqtt-telemetry-v1-valid-*.json"))
# invalid-schema cases per fixtures/README.md (backend-rule cases I-06/I-09/I-12 are intentionally excluded)
STATUS_INVALID = sorted(FIXTURE_DIR.glob("mqtt-status-v1-invalid-s0*.json"))
TELEMETRY_INVALID = [
    FIXTURE_DIR / f
    for f in (
        "mqtt-telemetry-v1-invalid-i01-source-prefix-mismatch.json",
        "mqtt-telemetry-v1-invalid-i02-raw-audio-field.json",
        "mqtt-telemetry-v1-invalid-i03-occupancy-state-free.json",
        "mqtt-telemetry-v1-invalid-i04-no-body.json",
        "mqtt-telemetry-v1-invalid-i05-devicetime-offset.json",
        "mqtt-telemetry-v1-invalid-i11-people-band.json",
    )
]


def _load(path):
    return json.loads(path.read_text(encoding="utf-8"))


def test_fixture_sets_not_empty() -> None:
    assert len(STATUS_VALID) == 3 and len(STATUS_INVALID) == 5
    assert len(TELEMETRY_VALID) == 4 and all(p.exists() for p in TELEMETRY_INVALID)


@pytest.mark.parametrize("path", STATUS_VALID, ids=lambda p: p.name)
def test_valid_status_fixtures_pass(validator: SchemaValidator, path) -> None:
    assert validator.errors(STATUS, _load(path)) == []


@pytest.mark.parametrize("path", TELEMETRY_VALID, ids=lambda p: p.name)
def test_valid_telemetry_fixtures_pass(validator: SchemaValidator, path) -> None:
    assert validator.errors(TELEMETRY, _load(path)) == []


@pytest.mark.parametrize("path", STATUS_INVALID, ids=lambda p: p.name)
def test_invalid_status_fixtures_fail(validator: SchemaValidator, path) -> None:
    assert validator.errors(STATUS, _load(path))


@pytest.mark.parametrize("path", TELEMETRY_INVALID, ids=lambda p: p.name)
def test_invalid_telemetry_fixtures_fail(validator: SchemaValidator, path) -> None:
    assert validator.errors(TELEMETRY, _load(path))


def _factory(device_id: str, room_id: str = "orion") -> PayloadFactory:
    ident = DeviceIdentity(
        device_id,
        room_id,
        "sim-0.1.0+presence@sim",
        ("occupancy", "sound", "item", "indicator"),
        "baseline-6-rooms",
        42,
    )
    return PayloadFactory(ident, 5, 10)


def test_generated_shapes_mirror_fixtures(validator: SchemaValidator) -> None:
    f = _factory("sim-orion-01")
    online_fixture = _load(FIXTURE_DIR / "mqtt-status-v1-valid-sim-online-connect.json")
    lwt_fixture = _load(FIXTURE_DIR / "mqtt-status-v1-valid-sim-offline-lwt.json")
    tel_fixture = _load(FIXTURE_DIR / "mqtt-telemetry-v1-valid-sim-occupancy-sound.json")
    lwt = f.lwt_status()
    online = f.online_status("connect")
    tel = f.telemetry(
        {
            "occupancy": {"state": "vacant", "confidence": 0.9},
            "sound": {"levelDbA": 34.5, "windowSec": 10, "calibrated": False},
        }
    )
    assert set(online) == set(online_fixture)
    assert set(lwt) == set(lwt_fixture)
    assert set(tel) == set(tel_fixture)
    assert lwt["seq"] == 0 and online["seq"] == 1 and tel["seq"] == 2


def test_all_generated_payloads_valid_for_six_devices(config, validator: SchemaValidator) -> None:
    for dev in config.devices:
        ident = DeviceIdentity(
            dev.device_id, dev.room_id, config.software_version, dev.capabilities, config.scenario, config.seed
        )
        f = PayloadFactory(ident, config.heartbeat_seconds, config.telemetry_seconds)
        sensors = SensorModel(
            dev.device_id, config.seed, dev.capabilities, dev.occupied_probability, config.telemetry_seconds
        )
        lwt = f.lwt_status()
        assert validator.errors(STATUS, lwt) == []
        assert (lwt["state"], lwt["reason"], lwt["seq"]) == ("offline", "lwt", 0)
        generated = [(STATUS, f.online_status("connect"))]
        for _ in range(25):
            generated.append((TELEMETRY, f.telemetry(sensors.step())))
            generated.append((STATUS, f.online_status("heartbeat")))
        generated.append((STATUS, f.shutdown_status()))
        seqs = []
        for kind, payload in generated:
            assert validator.errors(kind, payload) == [], (dev.device_id, kind, payload)
            assert payload["deviceId"] == dev.device_id
            assert payload["roomId"] == dev.room_id
            assert payload["bootId"] == f.boot_id
            assert payload["source"] == "simulated" and payload["deviceId"].startswith("sim-")
            seqs.append(payload["seq"])
        assert seqs == sorted(seqs) and len(set(seqs)) == len(seqs) and seqs[0] == 1
        assert generated[0][1]["sim"] == {"scenario": "baseline-6-rooms", "seed": config.seed}
        assert generated[-1][1]["state"] == "offline" and generated[-1][1]["reason"] == "shutdown"


def test_source_follows_device_prefix(validator: SchemaValidator) -> None:
    sim = _factory("sim-orion-01").online_status("connect")
    phys = _factory("pse84-orion-01").online_status("connect")
    assert sim["source"] == "simulated" and "sim" in sim
    assert phys["source"] == "physical" and "sim" not in phys
    assert validator.errors(STATUS, phys) == []


def test_validator_rejects_mislabelled_simulated_payload(validator: SchemaValidator) -> None:
    payload = _factory("sim-orion-01").online_status("connect")
    payload["source"] = "physical"
    assert validator.errors(STATUS, payload)


def test_boot_id_unique_per_process_start() -> None:
    assert _factory("sim-orion-01").boot_id != _factory("sim-orion-01").boot_id


def test_message_ids_unique() -> None:
    f = _factory("sim-orion-01")
    ids = {f.online_status("heartbeat")["messageId"] for _ in range(50)}
    assert len(ids) == 50


@pytest.mark.parametrize("device_id", DEVICE_IDS)
def test_topics_exact(device_id: str) -> None:
    assert topic("aau", device_id, STATUS) == f"spacepulse/v1/aau/devices/{device_id}/status"
    assert topic("aau", device_id, TELEMETRY) == f"spacepulse/v1/aau/devices/{device_id}/telemetry"


def test_unknown_topic_kind_rejected() -> None:
    with pytest.raises(ValueError):
        topic("aau", "sim-orion-01", "cmd")


def test_utc_time_format() -> None:
    assert utc_now_iso(datetime(2026, 11, 27, 9, 40, 0, 123456, tzinfo=UTC)) == "2026-11-27T09:40:00.123Z"


def test_sensor_model_is_deterministic_per_seed() -> None:
    caps = ("occupancy", "sound", "item", "indicator")
    a = [SensorModel("sim-orion-01", 42, caps, 0.5, 10).step() for _ in range(1)]
    s1 = SensorModel("sim-orion-01", 42, caps, 0.5, 10)
    s2 = SensorModel("sim-orion-01", 42, caps, 0.5, 10)
    s3 = SensorModel("sim-orion-01", 43, caps, 0.5, 10)
    r1 = [s1.step() for _ in range(30)]
    assert r1 == [s2.step() for _ in range(30)]
    assert r1 != [s3.step() for _ in range(30)]
    assert a[0] == r1[0]
