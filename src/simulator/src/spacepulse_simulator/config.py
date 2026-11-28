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

DEFAULT_SCENARIO_DIR = SIMULATOR_ROOT / "scenarios"
DEFAULT_CONFIG = DEFAULT_SCENARIO_DIR / "baseline-6-rooms.json"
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
# SR-OCC-09: SIM_SCENARIO is a bare bundled-scenario name (no separators, no absolute paths).
_SCENARIO_SELECT_RE = re.compile(r"[a-z0-9-]{1,40}")
OCCUPANCY_STATES = ("occupied", "vacant", "unknown")
ACTION_OCCUPANCY = "occupancy"
ACTION_OFFLINE = "device-offline"
ACTION_ONLINE = "device-online"
OFFLINE_MODES = ("graceful", "silent")
MAX_SCRIPT_SECONDS = 86_400
# FEAT-014 / ARCH-DEC-ITER03-1: SIM_SCENARIO (non-empty) => scenario mode; else SIM_MODE (default manual).
MODE_MANUAL = "manual"
MODE_SCENARIO = "scenario"
SIM_MODES = (MODE_MANUAL, MODE_SCENARIO)
# ``status.sim.scenario`` label of every device in manual (control panel) mode.
MANUAL_SCENARIO_LABEL = "manual-panel"
# Allow-lists: a scenario can never carry credentials, backend timers or extra identity fields.
_TOP_LEVEL_KEYS = frozenset({"scenario", "description", "orgId", "softwareVersion", "devices", "script"})
_DEVICE_KEYS = frozenset({"deviceId", "roomId", "capabilities", "occupiedProbability", "initialOccupancy"})
_SCRIPT_KEYS = frozenset({"durationSeconds", "repeat", "steps"})
_STEP_KEYS = {
    ACTION_OCCUPANCY: frozenset({"at", "room", "action", "state"}),
    ACTION_OFFLINE: frozenset({"at", "room", "action", "mode"}),
    ACTION_ONLINE: frozenset({"at", "room", "action", "reboot"}),
}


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
    # Only used when the scenario has a ``script`` (random occupancy is then disabled).
    initial_occupancy: str = "vacant"


@dataclass(frozen=True)
class ScriptStep:
    """One timed step; ``at`` is seconds after T0 (= all devices connected)."""

    at: float
    room_id: str
    device_id: str
    action: str
    state: str | None = None
    mode: str = "graceful"
    reboot: bool = False


@dataclass(frozen=True)
class Script:
    duration_seconds: float
    repeat: bool
    steps: tuple[ScriptStep, ...]  # sorted by (at, file order)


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
    script: Script | None = None
    # ``manual`` = control panel drives the devices (script/random walk ignored); ``scenario`` = legacy.
    mode: str = MODE_SCENARIO

    @property
    def manual(self) -> bool:
        return self.mode == MODE_MANUAL


def select_mode(env: Mapping[str, str]) -> str:
    """``SIM_SCENARIO`` non-empty wins (scenario mode); otherwise ``SIM_MODE`` (default ``manual``)."""
    if env.get("SIM_SCENARIO", ""):
        return MODE_SCENARIO
    raw = env.get("SIM_MODE", "").strip().lower() or MODE_MANUAL
    if raw not in SIM_MODES:
        raise ConfigError(f"SIM_MODE must be one of {SIM_MODES}, got {raw!r}")
    return raw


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
        unknown = set(item) - _DEVICE_KEYS
        if unknown:
            raise ConfigError(f"unknown device keys {sorted(unknown)} (credentials come from env only)")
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
        initial = item.get("initialOccupancy", "vacant")
        if initial not in OCCUPANCY_STATES:
            raise ConfigError(f"initialOccupancy for {device_id} must be one of {OCCUPANCY_STATES}")
        env_name = password_env_name(device_id)
        password = env.get(env_name, "")
        if require_passwords and not password:
            missing.append(env_name)
        devices.append(DeviceConfig(device_id, room_id, caps, prob, password, str(initial)))
    if missing:
        raise ConfigError("missing device password env vars: " + ", ".join(missing))
    return tuple(devices)


def _number(value: object, what: str) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)):
        raise ConfigError(f"{what} must be a number, got {value!r}")
    return float(value)


def _load_script(raw: object, devices: tuple[DeviceConfig, ...]) -> Script | None:
    """Parse and validate ``script`` (ARCH-DEC-ITER02-17). ``None`` = no script (random occupancy)."""
    if raw is None:
        return None
    if not isinstance(raw, dict):
        raise ConfigError("'script' must be an object")
    unknown = set(raw) - _SCRIPT_KEYS
    if unknown:
        raise ConfigError(f"unknown script keys {sorted(unknown)}")
    duration = _number(raw.get("durationSeconds"), "script.durationSeconds")
    if not 1 <= duration <= MAX_SCRIPT_SECONDS:
        raise ConfigError(f"script.durationSeconds must be 1..{MAX_SCRIPT_SECONDS}")
    repeat = raw.get("repeat", False)
    if not isinstance(repeat, bool):
        raise ConfigError("script.repeat must be a boolean")
    raw_steps = raw.get("steps")
    if not isinstance(raw_steps, list) or not raw_steps:
        raise ConfigError("script.steps must be a non-empty list")

    by_room: dict[str, list[DeviceConfig]] = {}
    for dev in devices:
        by_room.setdefault(dev.room_id, []).append(dev)

    indexed: list[tuple[float, int, ScriptStep]] = []
    for index, item in enumerate(raw_steps):
        where = f"script.steps[{index}]"
        if not isinstance(item, dict):
            raise ConfigError(f"{where} must be an object")
        action = item.get("action")
        if action not in _STEP_KEYS:
            raise ConfigError(f"{where}.action must be one of {sorted(_STEP_KEYS)}")
        unknown = set(item) - _STEP_KEYS[action]
        if unknown:
            raise ConfigError(f"{where}: keys {sorted(unknown)} not allowed for action {action!r}")
        at = _number(item.get("at"), f"{where}.at")
        if not 0 <= at <= duration:
            raise ConfigError(f"{where}.at must be 0..durationSeconds ({duration:g})")
        room = item.get("room")
        matches = by_room.get(room, []) if isinstance(room, str) else []
        if len(matches) != 1:
            raise ConfigError(f"{where}.room {room!r} must match exactly one device")
        dev = matches[0]
        state: str | None = None
        mode = "graceful"
        reboot = False
        if action == ACTION_OCCUPANCY:
            state = item.get("state")
            if state not in OCCUPANCY_STATES:
                raise ConfigError(f"{where}.state must be one of {OCCUPANCY_STATES}")
            if "occupancy" not in dev.capabilities:
                raise ConfigError(f"{where}: device {dev.device_id} has no occupancy capability")
        elif action == ACTION_OFFLINE:
            mode = item.get("mode", "graceful")
            if mode not in OFFLINE_MODES:
                raise ConfigError(f"{where}.mode must be one of {OFFLINE_MODES}")
        else:
            reboot = item.get("reboot", False)
            if not isinstance(reboot, bool):
                raise ConfigError(f"{where}.reboot must be a boolean")
        step = ScriptStep(at, dev.room_id, dev.device_id, str(action), state, str(mode), reboot)
        indexed.append((at, index, step))

    steps = tuple(step for _, _, step in sorted(indexed, key=lambda t: (t[0], t[1])))
    _check_online_sequence(steps, repeat)
    return Script(duration, repeat, steps)


def _check_online_sequence(steps: tuple[ScriptStep, ...], repeat: bool) -> None:
    """Offline/online must alternate per device; a repeating script must end with every device online."""
    offline_mode: dict[str, str] = {}
    for step in steps:
        if step.action == ACTION_OFFLINE:
            if step.device_id in offline_mode:
                raise ConfigError(f"{step.device_id}: device-offline at {step.at:g}s while already offline")
            offline_mode[step.device_id] = step.mode
        elif step.action == ACTION_ONLINE:
            if step.device_id not in offline_mode:
                raise ConfigError(f"{step.device_id}: device-online at {step.at:g}s without preceding device-offline")
            if step.reboot and offline_mode[step.device_id] != "graceful":
                raise ConfigError(f"{step.device_id}: reboot requires the preceding device-offline mode 'graceful'")
            del offline_mode[step.device_id]
    if repeat and offline_mode:
        raise ConfigError(f"repeating script ends with devices offline: {sorted(offline_mode)}")


def scenario_dir(env: Mapping[str, str]) -> Path:
    """Directory of bundled scenarios: ``SIM_SCENARIO_DIR`` (operator), else source tree, else ``./scenarios``."""
    raw = env.get("SIM_SCENARIO_DIR", "")
    if raw:
        return Path(raw)
    if DEFAULT_SCENARIO_DIR.is_dir():
        return DEFAULT_SCENARIO_DIR
    return Path.cwd() / "scenarios"  # container: WORKDIR /app, scenarios in /app/scenarios


def available_scenarios(directory: Path) -> list[str]:
    if not directory.is_dir():
        return []
    return sorted(p.stem for p in directory.glob("*.json") if _SCENARIO_SELECT_RE.fullmatch(p.stem))


def resolve_scenario(name: str, directory: Path) -> Path:
    """Map a bundled scenario name to ``<directory>/<name>.json`` (SR-OCC-09: no traversal, no paths)."""
    if not _SCENARIO_SELECT_RE.fullmatch(name):
        raise ConfigError("SIM_SCENARIO must match ^[a-z0-9-]{1,40}$ (a bundled scenario name, not a path)")
    base = directory.resolve()
    candidate = (base / f"{name}.json").resolve()
    if candidate.parent != base or not candidate.is_file():
        raise ConfigError(f"unknown SIM_SCENARIO {name!r}; available: {', '.join(available_scenarios(base)) or '-'}")
    return candidate


def _config_path(env: Mapping[str, str]) -> tuple[Path, str | None]:
    """``SIM_SCENARIO`` (bundled name) wins over ``SIM_CONFIG`` (path; image default)."""
    selected = env.get("SIM_SCENARIO", "")
    if selected:
        return resolve_scenario(selected, scenario_dir(env)), selected
    config_path = Path(env.get("SIM_CONFIG", "") or DEFAULT_CONFIG)
    if not config_path.is_absolute() and not config_path.exists():
        candidate = SIMULATOR_ROOT / config_path
        if candidate.exists():
            config_path = candidate
    return config_path, None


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
    mode = select_mode(env)

    config_path, selected = _config_path(env)
    try:
        scenario_doc = json.loads(config_path.read_text(encoding="utf-8"))
    except OSError as exc:
        raise ConfigError(f"cannot read SIM_CONFIG {config_path}: {exc}") from exc
    except json.JSONDecodeError as exc:
        raise ConfigError(f"SIM_CONFIG {config_path} is not valid JSON: {exc}") from exc
    if not isinstance(scenario_doc, dict):
        raise ConfigError("scenario file must contain a JSON object")
    unknown = set(scenario_doc) - _TOP_LEVEL_KEYS
    if unknown:
        raise ConfigError(f"unknown scenario keys {sorted(unknown)}")

    scenario = str(scenario_doc.get("scenario", ""))
    if not _SCENARIO_RE.match(scenario):
        raise ConfigError(f"invalid scenario name {scenario!r}")
    if selected is not None and scenario != selected:
        raise ConfigError(f"scenario file {config_path.name} declares scenario {scenario!r}, expected {selected!r}")
    software_version = str(scenario_doc.get("softwareVersion", "sim-0.1.0+presence@sim"))
    if not 1 <= len(software_version) <= 32:
        raise ConfigError("softwareVersion must be 1..32 chars")

    schema_dir = Path(env.get("SIM_SCHEMA_DIR", "") or DEFAULT_SCHEMA_DIR)
    if not schema_dir.is_dir():
        raise ConfigError(f"SIM_SCHEMA_DIR {schema_dir} is not a directory")

    devices = _load_devices(scenario_doc.get("devices"), env, require_passwords)
    if mode == MODE_MANUAL:
        lacking = [d.device_id for d in devices if "occupancy" not in d.capabilities]
        if lacking:
            raise ConfigError(f"manual mode needs the occupancy capability on every device: {lacking}")
    return SimConfig(
        host=env.get("SIM_MQTT_HOST", "") or "localhost",
        port=port,
        heartbeat_seconds=heartbeat,
        telemetry_seconds=telemetry,
        seed=seed,
        scenario=scenario,
        org_id=str(scenario_doc.get("orgId", "aau")),
        software_version=software_version,
        devices=devices,
        schema_dir=schema_dir,
        health_file=Path(env.get("SIM_HEALTH_FILE", "") or DEFAULT_HEALTH_FILE),
        config_path=config_path,
        script=_load_script(scenario_doc.get("script"), devices),
        mode=mode,
    )
