"""Simulator configuration: environment variables + scenario file.

Passwords are read from ``MQTT_DEVICE_PASSWORD_<DEVICEID upper snake>`` and are never logged
(``DeviceConfig.__repr__`` masks them).
"""

from __future__ import annotations

import json
import os
import re
import tempfile
from collections.abc import Mapping
from dataclasses import dataclass, field
from pathlib import Path

PACKAGE_DIR = Path(__file__).resolve().parent
# src/simulator/src/spacepulse_simulator -> src/simulator
SIMULATOR_ROOT = PACKAGE_DIR.parent.parent
# src/simulator -> repo root
REPO_ROOT = SIMULATOR_ROOT.parent.parent

DEFAULT_CONFIG = SIMULATOR_ROOT / "scenarios" / "baseline-6-rooms.json"
DEFAULT_SCHEMA_DIR = REPO_ROOT / "docs" / "architecture" / "contracts" / "schemas"
DEFAULT_HEALTH_FILE = Path(tempfile.gettempdir()) / "spacepulse-sim.heartbeat"

MAX_HEARTBEAT_SECONDS = 10
MAX_TELEMETRY_SECONDS = 10
# Default stays well inside the US-007 "at least every 10 s" limit (headroom for scheduling jitter).
DEFAULT_TELEMETRY_SECONDS = 5
VALID_CAPABILITIES = frozenset({"occupancy", "sound", "item", "indicator"})
_DEVICE_ID_RE = re.compile(r"^sim-[a-z0-9][a-z0-9-]{0,43}$")
_ROOM_ID_RE = re.compile(r"^[a-z0-9][a-z0-9-]{0,31}$")
_SCENARIO_RE = re.compile(r"^[a-z0-9][a-z0-9-]{0,47}$")


class ConfigError(ValueError):
    """Raised for invalid or incomplete configuration (fail fast at startup)."""


def password_env_name(device_id: str) -> str:
    """``sim-orion-01`` -> ``MQTT_DEVICE_PASSWORD_SIM_ORION_01``."""
    return "MQTT_DEVICE_PASSWORD_" + re.sub(r"[^A-Za-z0-9]", "_", device_id).upper()


@dataclass(frozen=True)
class DeviceConfig:
    device_id: str
    room_id: str
    capabilities: tuple[str, ...]
    occupied_probability: float
    password: str = field(repr=False, default="")


@dataclass(frozen=True)
class SimConfig:
    host: str
    port: int
    heartbeat_seconds: int
    telemetry_seconds: int
    seed: int
    scenario: str
    org_id: str
    software_version: str
    devices: tuple[DeviceConfig, ...]
    schema_dir: Path
    health_file: Path
    config_path: Path


def _int_env(env: Mapping[str, str], name: str, default: int) -> int:
    raw = env.get(name, "").strip()
    if raw == "":
        return default
    try:
        return int(raw)
    except ValueError as exc:
        raise ConfigError(f"{name} must be an integer, got {raw!r}") from exc


def _load_devices(raw: object, env: Mapping[str, str], require_passwords: bool) -> tuple[DeviceConfig, ...]:
    if not isinstance(raw, list) or not raw:
        raise ConfigError("scenario 'devices' must be a non-empty list")
    devices: list[DeviceConfig] = []
    seen: set[str] = set()
    missing: list[str] = []
    for item in raw:
        if not isinstance(item, dict):
            raise ConfigError("each device entry must be an object")
        device_id = str(item.get("deviceId", ""))
        room_id = str(item.get("roomId", ""))
        if not _DEVICE_ID_RE.match(device_id):
            raise ConfigError(f"simulated deviceId must match 'sim-...': {device_id!r}")
        if not _ROOM_ID_RE.match(room_id):
            raise ConfigError(f"invalid roomId {room_id!r} for {device_id}")
        if device_id in seen:
            raise ConfigError(f"duplicate deviceId {device_id}")
        seen.add(device_id)
        caps = tuple(item.get("capabilities", ["occupancy", "sound", "item", "indicator"]))
        if not caps or not set(caps) <= VALID_CAPABILITIES or len(set(caps)) != len(caps):
            raise ConfigError(f"invalid capabilities for {device_id}: {caps}")
        if not {"occupancy", "sound", "item"} & set(caps):
            raise ConfigError(f"{device_id} needs at least one telemetry capability")
        prob = float(item.get("occupiedProbability", 0.5))
        if not 0.0 <= prob <= 1.0:
            raise ConfigError(f"occupiedProbability out of range for {device_id}")
        env_name = password_env_name(device_id)
        password = env.get(env_name, "")
        if require_passwords and not password:
            missing.append(env_name)
        devices.append(DeviceConfig(device_id, room_id, caps, prob, password))
    if missing:
        raise ConfigError("missing device password env vars: " + ", ".join(missing))
    return tuple(devices)


def load_config(env: Mapping[str, str] | None = None, *, require_passwords: bool = True) -> SimConfig:
    """Build the configuration from ``env`` (defaults to ``os.environ``)."""
    env = os.environ if env is None else env

    heartbeat = _int_env(env, "SIM_HEARTBEAT_SECONDS", 5)
    if not 1 <= heartbeat <= MAX_HEARTBEAT_SECONDS:
        raise ConfigError(f"SIM_HEARTBEAT_SECONDS must be 1..{MAX_HEARTBEAT_SECONDS}, got {heartbeat}")
    telemetry = _int_env(env, "SIM_TELEMETRY_SECONDS", DEFAULT_TELEMETRY_SECONDS)
    if not 1 <= telemetry <= MAX_TELEMETRY_SECONDS:
        raise ConfigError(f"SIM_TELEMETRY_SECONDS must be 1..{MAX_TELEMETRY_SECONDS}, got {telemetry}")
    port = _int_env(env, "SIM_MQTT_PORT", 1883)
    if not 1 <= port <= 65535:
        raise ConfigError(f"SIM_MQTT_PORT out of range: {port}")
    seed = _int_env(env, "SIM_SEED", 42)

    config_path = Path(env.get("SIM_CONFIG", "") or DEFAULT_CONFIG)
    if not config_path.is_absolute() and not config_path.exists():
        candidate = SIMULATOR_ROOT / config_path
        if candidate.exists():
            config_path = candidate
    try:
        scenario_doc = json.loads(config_path.read_text(encoding="utf-8"))
    except OSError as exc:
        raise ConfigError(f"cannot read SIM_CONFIG {config_path}: {exc}") from exc
    except json.JSONDecodeError as exc:
        raise ConfigError(f"SIM_CONFIG {config_path} is not valid JSON: {exc}") from exc
    if not isinstance(scenario_doc, dict):
        raise ConfigError("scenario file must contain a JSON object")

    scenario = str(scenario_doc.get("scenario", ""))
    if not _SCENARIO_RE.match(scenario):
        raise ConfigError(f"invalid scenario name {scenario!r}")
    software_version = str(scenario_doc.get("softwareVersion", "sim-0.1.0+presence@sim"))
    if not 1 <= len(software_version) <= 32:
        raise ConfigError("softwareVersion must be 1..32 chars")

    schema_dir = Path(env.get("SIM_SCHEMA_DIR", "") or DEFAULT_SCHEMA_DIR)
    if not schema_dir.is_dir():
        raise ConfigError(f"SIM_SCHEMA_DIR {schema_dir} is not a directory")

    return SimConfig(
        host=env.get("SIM_MQTT_HOST", "") or "localhost",
        port=port,
        heartbeat_seconds=heartbeat,
        telemetry_seconds=telemetry,
        seed=seed,
        scenario=scenario,
        org_id=str(scenario_doc.get("orgId", "aau")),
        software_version=software_version,
        devices=_load_devices(scenario_doc.get("devices"), env, require_passwords),
        schema_dir=schema_dir,
        health_file=Path(env.get("SIM_HEALTH_FILE", "") or DEFAULT_HEALTH_FILE),
        config_path=config_path,
    )
