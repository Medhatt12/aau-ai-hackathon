"""One simulated device = one MQTT client connection (own username, own Last Will)."""

from __future__ import annotations

import logging
import threading
from collections.abc import Callable
from typing import Any, Protocol

from .config import DeviceConfig, SimConfig
from .indicator import AckDecision, SimulatedIndicator
from .payloads import (
    ACK,
    COMMAND,
    QOS,
    STATUS,
    TELEMETRY,
    DeviceIdentity,
    Payload,
    PayloadFactory,
    SchemaValidator,
    encode,
    topic,
)
from .sensors import Sensor, SensorModel

log = logging.getLogger(__name__)

KEEPALIVE_SECONDS = 15
RECONNECT_MIN_DELAY = 1
RECONNECT_MAX_DELAY = 30
MQTT_ERR_SUCCESS = 0

# Called on the publishing thread with the telemetry payload after it was handed to the client.
TelemetryListener = Callable[[Payload], None]
# Called with the indicator mode shown after a command was executed or after a simulated reboot.
IndicatorListener = Callable[[str], None]
# Extra "accept commands now?" gate (manual mode: False as soon as the panel requests Offline).
CommandGate = Callable[[], bool]


class PublishInfo(Protocol):
    @property
    def rc(self) -> int: ...

    def wait_for_publish(self, timeout: float | None = None) -> None: ...


class MqttClient(Protocol):
    """Subset of ``paho.mqtt.client.Client`` (2.x) used by the simulator."""

    on_connect: Any
    on_disconnect: Any
    on_message: Any

    def username_pw_set(self, username: str | None, password: str | None = None) -> None: ...
    def will_set(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> None: ...
    def reconnect_delay_set(self, min_delay: int = 1, max_delay: int = 120) -> None: ...
    def connect_async(self, host: str, port: int = 1883, keepalive: int = 60) -> None: ...
    def loop_start(self) -> Any: ...
    def loop_stop(self) -> Any: ...
    def publish(self, topic: str, payload: bytes, qos: int = 0, retain: bool = False) -> PublishInfo: ...
    def subscribe(self, topic: str, qos: int = 0) -> Any: ...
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
        sensors: Sensor | None = None,
        on_telemetry: TelemetryListener | None = None,
        on_indicator: IndicatorListener | None = None,
        accept_commands: CommandGate | None = None,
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
        # Injected sensor = manual mode (control panel, FEAT-014); default = seeded random walk.
        self.sensors: Sensor = sensors or SensorModel(
            device.device_id, config.seed, device.capabilities, device.occupied_probability, config.telemetry_seconds
        )
        self._on_telemetry = on_telemetry
        self._on_indicator = on_indicator
        self._accept_commands = accept_commands
        self.status_topic = topic(config.org_id, device.device_id, STATUS)
        self.telemetry_topic = topic(config.org_id, device.device_id, TELEMETRY)
        self.ack_topic = topic(config.org_id, device.device_id, ACK)
        self.command_topic = topic(config.org_id, device.device_id, COMMAND)
        self._topics = {STATUS: self.status_topic, TELEMETRY: self.telemetry_topic, ACK: self.ack_topic}
        # Simulated Eco/Comfort indicator (FEAT-007): in-memory only, boots in comfort (BR-025).
        self.indicator = SimulatedIndicator(device.device_id, validator, lambda: self.factory.now())
        self.connected = threading.Event()
        # Serialises seq allocation + client.publish across the paho network thread and main loop.
        self._publish_lock = threading.Lock()
        # Scenario script: device intentionally offline (US-007-AC4) and how ("graceful"/"silent").
        # Read/written under ``_publish_lock`` so no publish can slip past a device-offline step.
        self._script_offline = False
        self._offline_mode: str | None = None
        self.client = client_factory(device.device_id)
        self.client.on_connect = self._on_connect
        self.client.on_disconnect = self._on_disconnect
        self.client.on_message = self._on_message

    @property
    def device_id(self) -> str:
        return self.device.device_id

    @property
    def script_offline(self) -> bool:
        """True while a scenario ``device-offline`` step is in effect (excluded from health)."""
        return self._script_offline

    # ---- lifecycle -------------------------------------------------------------------------
    def start(self) -> None:
        """Register LWT, credentials and reconnect policy, then connect asynchronously."""
        self._register_will()
        self.client.username_pw_set(self.device_id, self.device.password)
        self.client.reconnect_delay_set(RECONNECT_MIN_DELAY, RECONNECT_MAX_DELAY)
        log.info(
            "connecting device=%s host=%s port=%s bootId=%s",
            self.device_id,
            self.config.host,
            self.config.port,
            self.factory.boot_id,
        )
        self._connect()

    def _register_will(self) -> None:
        lwt = self.factory.lwt_status()
        if not self.validator.is_valid(STATUS, lwt):
            raise RuntimeError(f"{self.device_id}: LWT payload invalid: {self.validator.errors(STATUS, lwt)}")
        self.client.will_set(self.status_topic, encode(lwt), qos=QOS, retain=True)

    def _connect(self) -> None:
        self.client.connect_async(self.config.host, self.config.port, keepalive=KEEPALIVE_SECONDS)
        self.client.loop_start()

    def stop(self, timeout: float = 2.0) -> None:
        """Graceful stop: retained ``offline``/``shutdown`` status, then DISCONNECT (no LWT)."""
        self._graceful_disconnect(timeout)
        log.info("disconnected device=%s", self.device_id)

    def _graceful_disconnect(self, timeout: float) -> None:
        if self.connected.is_set():
            info = self._publish(STATUS, self.factory.shutdown_status, retain=True, force=True)
            if info is not None and info.rc == MQTT_ERR_SUCCESS:
                try:
                    info.wait_for_publish(timeout)
                except (RuntimeError, ValueError) as exc:
                    log.warning("device=%s shutdown status not confirmed: %s", self.device_id, exc)
        self.connected.clear()
        self.client.disconnect()
        self.client.loop_stop()

    # ---- scenario script (US-007-AC4) --------------------------------------------------------
    def go_offline(self, mode: str = "graceful", timeout: float = 2.0) -> None:
        """Stop **all** publishes from this device until :meth:`go_online`.

        ``graceful``: retained ``offline``/``shutdown`` status, then DISCONNECT (backend: offline at once).
        ``silent``: keep the MQTT session (keep-alive pings only, so no LWT), publish nothing
        (backend: occupancy ``Unknown``/stale after 30 s, device offline after 30 s without messages).
        """
        if mode not in ("graceful", "silent"):
            raise ValueError(f"invalid offline mode {mode!r}")
        with self._publish_lock:
            if self._script_offline:
                return
            self._script_offline = True
            self._offline_mode = mode
        if mode == "graceful":
            self._graceful_disconnect(timeout)
        log.info("device=%s scripted offline mode=%s bootId=%s", self.device_id, mode, self.factory.boot_id)

    def go_online(self, *, reboot: bool = False) -> None:
        """End a scripted offline period.

        Default keeps the same ``bootId`` and continues ``seq`` (network-outage semantics), so the
        backend does not treat the device as rebooted. ``reboot=True`` (graceful only) starts a new
        ``bootId`` with ``seq`` restarting at 1.
        """
        with self._publish_lock:
            if not self._script_offline:
                return
            mode = self._offline_mode
            if reboot and mode != "graceful":
                raise ValueError("reboot requires a graceful offline period")
            if reboot:
                self.factory = self.factory.rebooted()
                self.indicator.reset()  # a rebooted device shows comfort and forgets handled commands
            self._script_offline = False
            self._offline_mode = None
        if reboot:
            self._notify_indicator()
        if mode == "graceful":
            self._register_will()  # LWT for the (possibly new) bootId; set before CONNECT
            log.info("device=%s scripted online (reconnect) bootId=%s", self.device_id, self.factory.boot_id)
            self._connect()  # CONNACK -> retained online/connect via _on_connect
        else:
            log.info("device=%s scripted online (resume) bootId=%s", self.device_id, self.factory.boot_id)
            if self.connected.is_set():
                self._publish(STATUS, lambda: self.factory.online_status("heartbeat", self.indicator.mode), retain=True)

    def set_occupancy(self, state: str) -> bool:
        """Scripted occupancy change: pin the state and publish one telemetry immediately.

        Returns True if handed to the client (False while offline: the state still applies later).
        """
        self.sensors.force(state)
        return self.telemetry()

    # ---- callbacks (paho network thread) -----------------------------------------------------
    def _on_connect(self, client: Any, userdata: Any, flags: Any, reason_code: Any, properties: Any = None) -> None:
        if _is_failure(reason_code):
            log.error("connect refused device=%s reason=%s", self.device_id, reason_code)
            return
        self.connected.set()
        log.info("connected device=%s", self.device_id)
        # Clean session: (re)subscribe on every CONNACK, before announcing online (mqtt:command@v1 §5.6).
        try:
            self.client.subscribe(self.command_topic, qos=QOS)
        except Exception as exc:  # noqa: BLE001 - telemetry/status must keep flowing without commands
            log.error("device=%s subscribe to cmd failed: %s", self.device_id, type(exc).__name__)
        # Suppressed while scripted offline (e.g. paho auto-reconnect during a silent window).
        self._publish(STATUS, lambda: self.factory.online_status("connect", self.indicator.mode), retain=True)

    def _on_disconnect(
        self, client: Any, userdata: Any, flags: Any = None, reason_code: Any = None, properties: Any = None
    ) -> None:
        self.connected.clear()
        if self._script_offline:
            log.info("disconnected device=%s reason=%s (scripted offline)", self.device_id, reason_code)
        else:
            log.warning("disconnected device=%s reason=%s (auto-reconnect)", self.device_id, reason_code)

    def _on_message(self, client: Any, userdata: Any, message: Any) -> None:
        """Indicator command (paho network thread, ARCH-DEC-ITER04-13): handled synchronously under
        the publish lock, never blocks (no ``wait_for_publish``). Logs IDs/outcomes only."""
        try:
            self.handle_command(message.topic, bytes(message.payload), retained=bool(getattr(message, "retain", False)))
        except Exception:  # never let an exception kill the paho network thread
            log.exception("device=%s command handling failed", self.device_id)

    def handle_command(self, received_topic: str, raw: bytes, *, retained: bool = False) -> AckDecision | None:
        """Validate/execute one ``cmd`` payload and publish the ack (+ ``change`` status after execution).

        Returns the decision that was published, or ``None`` if the command was dropped.
        """
        if received_topic != self.command_topic or retained:
            # Commands are never retained (mqtt:command@v1 §1): a retained copy is stale, never replay it.
            log.warning("device=%s command ignored (topic/retain) retained=%s", self.device_id, retained)
            return None
        gate = self._accept_commands
        if gate is not None and not gate():
            log.info("device=%s command dropped: device offline (panel)", self.device_id)
            return None
        with self._publish_lock:
            if self._script_offline:
                # Offline: no execution, no ack, no dedup entry (mqtt:command@v1 §5.7, US-021-AC7).
                log.info("device=%s command dropped: device offline (%s)", self.device_id, self._offline_mode)
                return None
            decision = self.indicator.handle(raw)
            if decision is None:
                log.warning(
                    "device=%s command dropped (undecodable) dropped=%s", self.device_id, self.indicator.dropped
                )
                return None
            self._publish_locked(
                ACK,
                self.factory.ack(
                    decision.command_id,
                    decision.attempt,
                    decision.result,
                    reason=decision.reason,
                    indicator_mode=decision.indicator_mode,
                    duplicate=decision.duplicate,
                ),
                retain=False,
            )
            if decision.executed:
                self._publish_locked(STATUS, self.factory.online_status("change", self.indicator.mode), retain=True)
        log.info(
            "device=%s indicator=%s commandId=%s attempt=%s result=%s reason=%s duplicate=%s",
            self.device_id,
            decision.indicator_mode,
            decision.command_id,
            decision.attempt,
            decision.result,
            decision.reason,
            decision.duplicate,
        )
        if decision.executed:
            self._notify_indicator()
        return decision

    def _notify_indicator(self) -> None:
        listener = self._on_indicator
        if listener is None:
            return
        try:
            listener(self.indicator.mode)
        except Exception:  # a readout problem must never affect the device
            log.exception("device=%s indicator listener failed", self.device_id)

    # ---- periodic publishes --------------------------------------------------------------------
    def heartbeat(self) -> bool:
        """Publish retained ``online``/``heartbeat`` status. Returns True if handed to the client."""
        if not self.connected.is_set() or self._script_offline:
            return False
        info = self._publish(STATUS, lambda: self.factory.online_status("heartbeat", self.indicator.mode), retain=True)
        return info is not None and info.rc == MQTT_ERR_SUCCESS

    def telemetry(self) -> bool:
        """Publish one telemetry message (QoS 1, not retained)."""
        if not self.connected.is_set() or self._script_offline:
            return False
        body = self.sensors.step()
        built: list[Payload] = []

        def build() -> Payload:
            payload = self.factory.telemetry(body)
            built.append(payload)
            return payload

        info = self._publish(TELEMETRY, build, retain=False)
        ok = info is not None and info.rc == MQTT_ERR_SUCCESS
        if ok and built and self._on_telemetry is not None:
            try:
                self._on_telemetry(built[0])
            except Exception:  # a readout problem must never stop publishing (SR-PNL-07)
                log.exception("device=%s telemetry listener failed", self.device_id)
        return ok

    def _publish(
        self, kind: str, build: Callable[[], Payload], *, retain: bool, force: bool = False
    ) -> PublishInfo | None:
        """Build the payload (allocates the next ``seq``) and hand it to the client atomically.

        ``_on_connect`` runs on the paho network thread while heartbeat/telemetry run on the main
        loop; holding one lock around "next seq + publish" keeps ``seq`` monotonic on the wire.
        While scripted offline nothing is published unless ``force`` (the graceful offline status).
        """
        with self._publish_lock:
            if self._script_offline and not force:
                log.debug("device=%s scripted offline, %s suppressed", self.device_id, kind)
                return None
            return self._publish_locked(kind, build(), retain=retain)

    def _publish_locked(self, kind: str, payload: Payload, *, retain: bool) -> PublishInfo | None:
        """Schema-check and hand one payload to the client. Caller holds ``_publish_lock``; never blocks."""
        errors = self.validator.errors(kind, payload)
        if errors:
            log.error("device=%s %s payload failed schema, skipped: %s", self.device_id, kind, "; ".join(errors))
            return None
        info = self.client.publish(self._topics[kind], encode(payload), qos=QOS, retain=retain)
        if info.rc != MQTT_ERR_SUCCESS:
            log.warning("device=%s publish %s rc=%s seq=%s", self.device_id, kind, info.rc, payload["seq"])
        else:
            log.debug("device=%s published %s seq=%s", self.device_id, kind, payload["seq"])
        return info
