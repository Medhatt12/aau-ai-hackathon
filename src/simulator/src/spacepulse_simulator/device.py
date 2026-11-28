"""One simulated device = one MQTT client connection (own username, own Last Will)."""

from __future__ import annotations

import logging
import threading
from collections.abc import Callable
from typing import Any, Protocol

from .config import DeviceConfig, SimConfig
from .payloads import QOS, STATUS, TELEMETRY, DeviceIdentity, Payload, PayloadFactory, SchemaValidator, encode, topic
from .sensors import SensorModel

log = logging.getLogger(__name__)

KEEPALIVE_SECONDS = 15
RECONNECT_MIN_DELAY = 1
RECONNECT_MAX_DELAY = 30
MQTT_ERR_SUCCESS = 0


class PublishInfo(Protocol):
    rc: int

    def wait_for_publish(self, timeout: float | None = None) -> None: ...


class MqttClient(Protocol):
    """Subset of ``paho.mqtt.client.Client`` (2.x) used by the simulator."""

    on_connect: Any
    on_disconnect: Any

    def username_pw_set(self, username: str | None, password: str | None = None) -> None: ...
    def will_set(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> None: ...
    def reconnect_delay_set(self, min_delay: int = 1, max_delay: int = 120) -> None: ...
    def connect_async(self, host: str, port: int = 1883, keepalive: int = 60) -> None: ...
    def loop_start(self) -> Any: ...
    def loop_stop(self) -> Any: ...
    def publish(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> PublishInfo: ...
    def disconnect(self) -> Any: ...


ClientFactory = Callable[[str], MqttClient]


def paho_client_factory(device_id: str) -> MqttClient:
    """Real paho-mqtt 2.x client, MQTT 3.1.1, callback API v2."""
    from paho.mqtt.client import Client, MQTTv311
    from paho.mqtt.enums import CallbackAPIVersion

    client: MqttClient = Client(
        callback_api_version=CallbackAPIVersion.VERSION2,
        client_id=device_id,
        protocol=MQTTv311,
        clean_session=True,
    )
    return client


def _is_failure(reason_code: Any) -> bool:
    failure = getattr(reason_code, "is_failure", None)
    if failure is not None:
        return bool(failure)
    return bool(reason_code)


class SimulatedDevice:
    def __init__(
        self,
        device: DeviceConfig,
        config: SimConfig,
        validator: SchemaValidator,
        client_factory: ClientFactory = paho_client_factory,
        factory: PayloadFactory | None = None,
    ) -> None:
        self.config = config
        self.device = device
        self.validator = validator
        self.factory = factory or PayloadFactory(
            DeviceIdentity(
                device_id=device.device_id,
                room_id=device.room_id,
                software_version=config.software_version,
                capabilities=device.capabilities,
                scenario=config.scenario,
                seed=config.seed,
            ),
            config.heartbeat_seconds,
            config.telemetry_seconds,
        )
        self.sensors = SensorModel(
            device.device_id, config.seed, device.capabilities, device.occupied_probability, config.telemetry_seconds
        )
        self.status_topic = topic(config.org_id, device.device_id, STATUS)
        self.telemetry_topic = topic(config.org_id, device.device_id, TELEMETRY)
        self.connected = threading.Event()
        # Serialises seq allocation + client.publish across the paho network thread and main loop.
        self._publish_lock = threading.Lock()
        self.client = client_factory(device.device_id)
        self.client.on_connect = self._on_connect
        self.client.on_disconnect = self._on_disconnect

    @property
    def device_id(self) -> str:
        return self.device.device_id

    # ---- lifecycle -------------------------------------------------------------------------
    def start(self) -> None:
        """Register LWT, credentials and reconnect policy, then connect asynchronously."""
        lwt = self.factory.lwt_status()
        if not self.validator.is_valid(STATUS, lwt):
            raise RuntimeError(f"{self.device_id}: LWT payload invalid: {self.validator.errors(STATUS, lwt)}")
        self.client.will_set(self.status_topic, encode(lwt), qos=QOS, retain=True)
        self.client.username_pw_set(self.device_id, self.device.password)
        self.client.reconnect_delay_set(RECONNECT_MIN_DELAY, RECONNECT_MAX_DELAY)
        log.info(
            "connecting device=%s host=%s port=%s bootId=%s",
            self.device_id, self.config.host, self.config.port, self.factory.boot_id,
        )
        self.client.connect_async(self.config.host, self.config.port, keepalive=KEEPALIVE_SECONDS)
        self.client.loop_start()

    def stop(self, timeout: float = 2.0) -> None:
        """Graceful stop: retained ``offline``/``shutdown`` status, then DISCONNECT (no LWT)."""
        if self.connected.is_set():
            info = self._publish(STATUS, self.factory.shutdown_status, retain=True)
            if info is not None and info.rc == MQTT_ERR_SUCCESS:
                try:
                    info.wait_for_publish(timeout)
                except (RuntimeError, ValueError) as exc:
                    log.warning("device=%s shutdown status not confirmed: %s", self.device_id, exc)
        self.connected.clear()
        self.client.disconnect()
        self.client.loop_stop()
        log.info("disconnected device=%s", self.device_id)

    # ---- callbacks (paho network thread) -----------------------------------------------------
    def _on_connect(self, client: Any, userdata: Any, flags: Any, reason_code: Any, properties: Any = None) -> None:
        if _is_failure(reason_code):
            log.error("connect refused device=%s reason=%s", self.device_id, reason_code)
            return
        self.connected.set()
        log.info("connected device=%s", self.device_id)
        self._publish(STATUS, lambda: self.factory.online_status("connect"), retain=True)

    def _on_disconnect(
        self, client: Any, userdata: Any, flags: Any = None, reason_code: Any = None, properties: Any = None
    ) -> None:
        self.connected.clear()
        log.warning("disconnected device=%s reason=%s (auto-reconnect)", self.device_id, reason_code)

    # ---- periodic publishes --------------------------------------------------------------------
    def heartbeat(self) -> bool:
        """Publish retained ``online``/``heartbeat`` status. Returns True if handed to the client."""
        if not self.connected.is_set():
            return False
        info = self._publish(STATUS, lambda: self.factory.online_status("heartbeat"), retain=True)
        return info is not None and info.rc == MQTT_ERR_SUCCESS

    def telemetry(self) -> bool:
        """Publish one telemetry message (QoS 1, not retained)."""
        if not self.connected.is_set():
            return False
        body = self.sensors.step()
        info = self._publish(TELEMETRY, lambda: self.factory.telemetry(body), retain=False)
        return info is not None and info.rc == MQTT_ERR_SUCCESS

    def _publish(self, kind: str, build: Callable[[], Payload], *, retain: bool) -> PublishInfo | None:
        """Build the payload (allocates the next ``seq``) and hand it to the client atomically.

        ``_on_connect`` runs on the paho network thread while heartbeat/telemetry run on the main
        loop; holding one lock around "next seq + publish" keeps ``seq`` monotonic on the wire.
        """
        with self._publish_lock:
            payload = build()
            errors = self.validator.errors(kind, payload)
            if errors:
                log.error("device=%s %s payload failed schema, skipped: %s", self.device_id, kind, "; ".join(errors))
                return None
            target = self.status_topic if kind == STATUS else self.telemetry_topic
            info = self.client.publish(target, encode(payload), qos=QOS, retain=retain)
        if info.rc != MQTT_ERR_SUCCESS:
            log.warning("device=%s publish %s rc=%s seq=%s", self.device_id, kind, info.rc, payload["seq"])
        else:
            log.debug("device=%s published %s seq=%s", self.device_id, kind, payload["seq"])
        return info
