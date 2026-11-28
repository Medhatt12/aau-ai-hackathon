from __future__ import annotations

from pathlib import Path

import pytest

from spacepulse_simulator.config import ConfigError, load_config, password_env_name

from .conftest import DEVICE_IDS, base_env


def test_defaults_load_six_seeded_devices(config) -> None:
    assert config.host == "localhost"
    assert config.port == 1883
    assert config.heartbeat_seconds == 5
    assert config.telemetry_seconds == 5
    assert config.org_id == "aau"
    assert config.scenario == "baseline-6-rooms"
    assert [d.device_id for d in config.devices] == DEVICE_IDS
    assert {d.device_id: d.room_id for d in config.devices} == {
        "sim-orion-01": "orion",
        "sim-vega-01": "vega",
        "sim-lyra-01": "lyra",
        "sim-nova-01": "nova",
        "sim-polaris-01": "polaris",
        "sim-cygnus-01": "cygnus",
    }


def test_password_env_name() -> None:
    assert password_env_name("sim-orion-01") == "MQTT_DEVICE_PASSWORD_SIM_ORION_01"


@pytest.mark.parametrize("value", ["11", "60", "0", "-1"])
def test_heartbeat_out_of_range_rejected(value: str) -> None:
    with pytest.raises(ConfigError, match="SIM_HEARTBEAT_SECONDS"):
        load_config(base_env(SIM_HEARTBEAT_SECONDS=value))


def test_heartbeat_ten_accepted() -> None:
    assert load_config(base_env(SIM_HEARTBEAT_SECONDS="10")).heartbeat_seconds == 10


@pytest.mark.parametrize("value", ["11", "60", "0", "-1"])
def test_telemetry_out_of_range_rejected(value: str) -> None:
    with pytest.raises(ConfigError, match="SIM_TELEMETRY_SECONDS"):
        load_config(base_env(SIM_TELEMETRY_SECONDS=value))


@pytest.mark.parametrize("value", ["1", "10"])
def test_telemetry_bounds_accepted(value: str) -> None:
    assert load_config(base_env(SIM_TELEMETRY_SECONDS=value)).telemetry_seconds == int(value)


def test_non_integer_rejected() -> None:
    with pytest.raises(ConfigError):
        load_config(base_env(SIM_HEARTBEAT_SECONDS="five"))


def test_missing_password_fails_fast_without_leaking_values() -> None:
    env = base_env()
    del env["MQTT_DEVICE_PASSWORD_SIM_NOVA_01"]
    with pytest.raises(ConfigError) as exc:
        load_config(env)
    assert "MQTT_DEVICE_PASSWORD_SIM_NOVA_01" in str(exc.value)
    assert "test-only-not-a-secret" not in str(exc.value)


def test_password_not_in_repr(config) -> None:
    assert "test-only-not-a-secret" not in repr(config)


def test_env_overrides(tmp_path: Path) -> None:
    cfg = load_config(base_env(SIM_MQTT_HOST="mosquitto", SIM_MQTT_PORT="1884", SIM_SEED="7"))
    assert (cfg.host, cfg.port, cfg.seed) == ("mosquitto", 1884, 7)


def test_non_sim_device_rejected(tmp_path: Path) -> None:
    scenario = tmp_path / "s.json"
    scenario.write_text(
        '{"scenario":"x","devices":[{"deviceId":"pse84-orion-01","roomId":"orion"}]}', encoding="utf-8"
    )
    with pytest.raises(ConfigError, match="sim-"):
        load_config(base_env(SIM_CONFIG=str(scenario)), require_passwords=False)


def test_missing_schema_dir_rejected(tmp_path: Path) -> None:
    with pytest.raises(ConfigError, match="SIM_SCHEMA_DIR"):
        load_config(base_env(SIM_SCHEMA_DIR=str(tmp_path / "nope")))
