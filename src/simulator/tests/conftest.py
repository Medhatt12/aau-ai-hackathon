from __future__ import annotations

import json
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import pytest

from spacepulse_simulator.config import DEFAULT_SCHEMA_DIR, SimConfig, load_config, password_env_name
from spacepulse_simulator.payloads import SchemaValidator

FIXTURE_DIR = DEFAULT_SCHEMA_DIR.parent / "fixtures"
DEVICE_IDS = [
    "sim-orion-01",
    "sim-vega-01",
    "sim-lyra-01",
    "sim-nova-01",
    "sim-polaris-01",
    "sim-cygnus-01",
]


def base_env(**overrides: str) -> dict[str, str]:
    # Dummy, test-only values: the simulator never logs or validates the content.
    env = {password_env_name(d): "test-only-not-a-secret" for d in DEVICE_IDS}
    env.update(overrides)
    return env


@pytest.fixture
def env(tmp_path: Path) -> dict[str, str]:
    return base_env(SIM_HEALTH_FILE=str(tmp_path / "health" / "sim.heartbeat"))


@pytest.fixture
def config(env: dict[str, str]) -> SimConfig:
    return load_config(env)


@pytest.fixture(scope="session")
def validator() -> SchemaValidator:
    return SchemaValidator(DEFAULT_SCHEMA_DIR)


@dataclass
class FakeInfo:
    rc: int = 0
    waited: bool = False

    def wait_for_publish(self, timeout: float | None = None) -> None:
        self.waited = True


@dataclass
class Published:
    topic: str
    payload: dict[str, Any]
    qos: int
    retain: bool


@dataclass
class FakeClient:
    """Records calls in order; ``connected`` controls publish rc like paho (4 = MQTT_ERR_NO_CONN)."""

    client_id: str
    calls: list[str] = field(default_factory=list)
    published: list[Published] = field(default_factory=list)
    will: Published | None = None
    credentials: tuple[str | None, str | None] | None = None
    reconnect_delay: tuple[int, int] | None = None
    connect_args: tuple[str, int, int] | None = None
    on_connect: Any = None
    on_disconnect: Any = None
    on_message: Any = None
    publish_rc: int = 0
    subscriptions: list[tuple[str, int]] = field(default_factory=list)

    def username_pw_set(self, username: str | None, password: str | None = None) -> None:
        self.calls.append("username_pw_set")
        self.credentials = (username, password)

    def will_set(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> None:
        self.calls.append("will_set")
        self.will = Published(topic, json.loads(payload), qos, retain)

    def reconnect_delay_set(self, min_delay: int = 1, max_delay: int = 120) -> None:
        self.calls.append("reconnect_delay_set")
        self.reconnect_delay = (min_delay, max_delay)

    def connect_async(self, host: str, port: int = 1883, keepalive: int = 60) -> None:
        self.calls.append("connect_async")
        self.connect_args = (host, port, keepalive)

    def loop_start(self) -> None:
        self.calls.append("loop_start")

    def loop_stop(self) -> None:
        self.calls.append("loop_stop")

    def publish(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> FakeInfo:
        self.calls.append("publish")
        self.published.append(Published(topic, json.loads(payload), qos, retain))
        return FakeInfo(rc=self.publish_rc)

    def disconnect(self) -> None:
        self.calls.append("disconnect")

    def subscribe(self, topic: str, qos: int = 0) -> tuple[int, int]:
        self.calls.append("subscribe")
        self.subscriptions.append((topic, qos))
        return (0, len(self.subscriptions))

    # test helpers -------------------------------------------------------------------------
    def simulate_message(self, topic: str, payload: bytes, retain: bool = False) -> None:
        self.on_message(self, None, _Message(topic, payload, retain))

    def simulate_connect(self, failure: bool = False) -> None:
        self.on_connect(self, None, {}, _RC(failure), None)

    def simulate_disconnect(self) -> None:
        self.on_disconnect(self, None, {}, _RC(True), None)


@dataclass
class _RC:
    is_failure: bool


@dataclass
class _Message:
    """Shape of ``paho.mqtt.client.MQTTMessage`` used by the device callback."""

    topic: str
    payload: bytes
    retain: bool = False


@pytest.fixture
def clients() -> dict[str, FakeClient]:
    return {}


@pytest.fixture
def client_factory(clients: dict[str, FakeClient]) -> Any:
    def factory(device_id: str) -> FakeClient:
        client = FakeClient(device_id)
        clients[device_id] = client
        return client

    return factory
