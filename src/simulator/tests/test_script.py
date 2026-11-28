"""Scenario scripts: ghost-booking content, loader validation, scenario selection (SR-OCC-09),
timing/determinism with a fake clock (OT-02, US-007-AC3) and offline/online (OT-03, US-007-AC4)."""

from __future__ import annotations

import itertools
import json
import threading
import time
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import pytest

from spacepulse_simulator.config import (
    DEFAULT_SCENARIO_DIR,
    ConfigError,
    SimConfig,
    load_config,
    resolve_scenario,
)
from spacepulse_simulator.payloads import STATUS, TELEMETRY, SchemaValidator
from spacepulse_simulator.runner import Runner

from .conftest import DEVICE_IDS, FakeClient, FakeInfo, base_env

TICK = 0.25
GHOST = "ghost-booking"


# ---- harness ---------------------------------------------------------------------------------
@dataclass
class Wire:
    """Every publish of every device, in order, with the (fake or real) monotonic time."""

    now: Callable[[], float]
    events: list[tuple[float, str, str, dict[str, Any], bool]] = field(default_factory=list)


@dataclass
class TimedClient(FakeClient):
    wire: Wire | None = None
    auto_connect: bool = True

    def loop_start(self) -> None:
        super().loop_start()
        if self.auto_connect:  # CONNACK right away (paho would deliver it on its network thread)
            self.simulate_connect()

    def publish(self, topic: str, payload: Any = None, qos: int = 0, retain: bool = False) -> FakeInfo:
        info = super().publish(topic, payload, qos, retain)
        assert self.wire is not None
        kind = STATUS if topic.endswith("/status") else TELEMETRY
        self.wire.events.append((self.wire.now(), self.client_id, kind, json.loads(payload), retain))
        return info


class FakeClock:
    def __init__(self) -> None:
        self.t = 0.0

    def __call__(self) -> float:
        return self.t


def make_runner(
    config: SimConfig, validator: SchemaValidator, now: Callable[[], float], late: frozenset[str] = frozenset()
) -> tuple[Runner, Wire, dict[str, TimedClient]]:
    """Runner with timed fake clients; devices in ``late`` do not auto-connect on ``loop_start``."""
    wire = Wire(now=now)
    clients: dict[str, TimedClient] = {}

    def factory(device_id: str) -> TimedClient:
        client = TimedClient(device_id, wire=wire, auto_connect=device_id not in late)
        clients[device_id] = client
        return client

    return Runner(config, factory, validator, monotonic=now), wire, clients


def drive(runner: Runner, clock: FakeClock, until: float) -> None:
    runner.start()
    for i in range(int(until / TICK) + 1):
        clock.t = i * TICK
        runner.tick(clock.t)


def ghost_config(tmp_path: Path, **env: str) -> SimConfig:
    return load_config(base_env(SIM_SCENARIO=GHOST, SIM_HEALTH_FILE=str(tmp_path / "hb"), **env))


def write_scenario(tmp_path: Path, script: dict[str, Any], devices: list[str] | None = None, **extra: Any) -> Path:
    rooms = devices or ["orion", "vega"]
    doc: dict[str, Any] = {
        "scenario": "test-script",
        "orgId": "aau",
        "devices": [{"deviceId": f"sim-{r}-01", "roomId": r} for r in rooms],
        "script": script,
    }
    doc.update(extra)
    path = tmp_path / "scenario.json"
    path.write_text(json.dumps(doc), encoding="utf-8")
    return path


def custom_config(tmp_path: Path, script: dict[str, Any], **kw: Any) -> SimConfig:
    path = write_scenario(tmp_path, script, **kw)
    # FEAT-014: without SIM_SCENARIO the default is manual mode; scripts need the legacy scenario mode.
    return load_config(base_env(SIM_CONFIG=str(path), SIM_HEALTH_FILE=str(tmp_path / "hb"), SIM_MODE="scenario"))


def occ_state(payload: dict[str, Any]) -> str | None:
    occ = payload.get("occupancy")
    return occ["state"] if occ else None


# ---- ghost-booking content (PO-DEC-ITER02-9 / V-12) ------------------------------------------
def test_ghost_booking_selected_by_name_and_meets_minimum_content(tmp_path: Path) -> None:
    cfg = ghost_config(tmp_path)
    script = cfg.script
    assert script is not None
    assert cfg.scenario == GHOST
    assert sorted(d.device_id for d in cfg.devices) == sorted(DEVICE_IDS)
    assert script.duration_seconds >= 600 and script.repeat is True
    initial = {d.room_id: d.initial_occupancy for d in cfg.devices}
    steps = script.steps

    for room in ("orion", "vega"):  # vacant throughout, never offline
        assert initial[room] == "vacant"
        own = [s for s in steps if s.room_id == room]
        assert own and all(s.action == "occupancy" and s.state == "vacant" for s in own)

    offline = [s for s in steps if s.room_id == "polaris" and s.action == "device-offline"]
    online = [s for s in steps if s.room_id == "polaris" and s.action == "device-online"]
    assert len(offline) == len(online) == 1
    assert online[0].at - offline[0].at >= 180
    assert online[0].reboot is False  # same bootId: outage, not reboot

    lyra = [s for s in steps if s.room_id == "lyra"]
    states = [s.state for s in lyra]
    assert all(a != b for a, b in itertools.pairwise(states)), "Lyra must alternate"
    times = [s.at for s in lyra] + [script.duration_seconds + lyra[0].at]  # include loop wrap
    assert max(b - a for a, b in itertools.pairwise(times)) <= 60
    assert lyra[-1].state != lyra[0].state  # alternation also holds across the loop restart


def test_every_bundled_scenario_loads_and_keeps_device_identity() -> None:
    """scenario_cannot_override_device_identity: bundled scenarios share the seeded registry map."""
    names = sorted(p.stem for p in DEFAULT_SCENARIO_DIR.glob("*.json"))
    assert {"baseline-6-rooms", GHOST} <= set(names)
    maps = []
    for name in names:
        cfg = load_config(base_env(SIM_SCENARIO=name))
        maps.append({d.device_id: d.room_id for d in cfg.devices})
    assert all(m == maps[0] for m in maps)


# ---- scenario selection (SR-OCC-09) -----------------------------------------------------------
@pytest.mark.parametrize(
    "name",
    [
        "../../etc/x",
        "ghost-booking/../x",
        "..",
        "/etc/passwd",
        "C:\\Windows\\x",
        "ghost-booking.json",
        "Ghost-Booking",
        "ghost_booking",
        "a" * 41,
        "ghost-booking\n",
    ],
)
def test_scenario_name_traversal_rejected(name: str) -> None:
    with pytest.raises(ConfigError, match="SIM_SCENARIO"):
        load_config(base_env(SIM_SCENARIO=name))


def test_unknown_scenario_rejected_and_lists_available() -> None:
    with pytest.raises(ConfigError, match="unknown SIM_SCENARIO") as exc:
        load_config(base_env(SIM_SCENARIO="no-such-scenario"))
    assert GHOST in str(exc.value)


def test_scenario_outside_directory_not_reachable(tmp_path: Path) -> None:
    (tmp_path / "outside.json").write_text("{}", encoding="utf-8")
    inner = tmp_path / "scenarios"
    inner.mkdir()
    with pytest.raises(ConfigError, match="unknown SIM_SCENARIO"):
        resolve_scenario("outside", inner)


def test_unknown_scenario_exits_non_zero(monkeypatch: pytest.MonkeyPatch) -> None:
    from spacepulse_simulator.__main__ import main

    for key, value in base_env(SIM_SCENARIO="../../etc/x").items():
        monkeypatch.setenv(key, value)
    assert main() == 2


def test_sim_scenario_wins_over_sim_config(tmp_path: Path) -> None:
    cfg = load_config(base_env(SIM_SCENARIO=GHOST, SIM_CONFIG=str(DEFAULT_SCENARIO_DIR / "baseline-6-rooms.json")))
    assert cfg.scenario == GHOST and cfg.script is not None


def test_scenario_dir_env_override(tmp_path: Path) -> None:
    src = json.loads((DEFAULT_SCENARIO_DIR / "baseline-6-rooms.json").read_text(encoding="utf-8"))
    src["scenario"] = "mine"
    (tmp_path / "mine.json").write_text(json.dumps(src), encoding="utf-8")
    cfg = load_config(base_env(SIM_SCENARIO="mine", SIM_SCENARIO_DIR=str(tmp_path)))
    assert cfg.scenario == "mine"


def test_scenario_name_must_match_file(tmp_path: Path) -> None:
    src = json.loads((DEFAULT_SCENARIO_DIR / "baseline-6-rooms.json").read_text(encoding="utf-8"))
    (tmp_path / "other.json").write_text(json.dumps(src), encoding="utf-8")
    with pytest.raises(ConfigError, match="declares scenario"):
        load_config(base_env(SIM_SCENARIO="other", SIM_SCENARIO_DIR=str(tmp_path)))


# ---- loader validation -------------------------------------------------------------------------
OK_STEP = {"at": 0, "room": "orion", "action": "occupancy", "state": "vacant"}


@pytest.mark.parametrize(
    ("script", "match"),
    [
        ({"durationSeconds": 0, "steps": [OK_STEP]}, "durationSeconds"),
        ({"durationSeconds": True, "steps": [OK_STEP]}, "durationSeconds"),
        ({"durationSeconds": "60", "steps": [OK_STEP]}, "durationSeconds"),
        ({"durationSeconds": 60, "steps": []}, "steps"),
        ({"durationSeconds": 60, "repeat": "yes", "steps": [OK_STEP]}, "repeat"),
        ({"durationSeconds": 60, "steps": [OK_STEP], "graceSeconds": 5}, "unknown script keys"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "at": 61}]}, "at must be"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "at": -1}]}, "at must be"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "room": "atlas"}]}, "exactly one device"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "state": "busy"}]}, "state"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "action": "explode"}]}, "action"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "deviceId": "sim-vega-01"}]}, "not allowed"),
        ({"durationSeconds": 60, "steps": [{**OK_STEP, "mode": "silent"}]}, "not allowed"),
        (
            {"durationSeconds": 60, "steps": [{"at": 1, "room": "orion", "action": "device-offline", "mode": "x"}]},
            "mode",
        ),
        (
            {
                "durationSeconds": 60,
                "steps": [
                    {"at": 1, "room": "orion", "action": "device-offline"},
                    {"at": 2, "room": "orion", "action": "device-offline"},
                ],
            },
            "already offline",
        ),
        ({"durationSeconds": 60, "steps": [{"at": 1, "room": "orion", "action": "device-online"}]}, "without"),
        (
            {"durationSeconds": 60, "repeat": True, "steps": [{"at": 1, "room": "orion", "action": "device-offline"}]},
            "ends with devices offline",
        ),
        (
            {
                "durationSeconds": 60,
                "steps": [
                    {"at": 1, "room": "orion", "action": "device-offline", "mode": "silent"},
                    {"at": 2, "room": "orion", "action": "device-online", "reboot": True},
                ],
            },
            "reboot requires",
        ),
    ],
)
def test_invalid_scripts_rejected(tmp_path: Path, script: dict[str, Any], match: str) -> None:
    with pytest.raises(ConfigError, match=match):
        custom_config(tmp_path, script)


def test_scenario_cannot_set_credentials_timers_or_identity(tmp_path: Path) -> None:
    script = {"durationSeconds": 60, "steps": [OK_STEP]}
    with pytest.raises(ConfigError, match="unknown scenario keys"):
        custom_config(tmp_path, script, gracePeriodSeconds=5)
    doc = json.loads(write_scenario(tmp_path, script).read_text(encoding="utf-8"))
    doc["devices"][0]["password"] = "not-allowed"
    path = tmp_path / "pw.json"
    path.write_text(json.dumps(doc), encoding="utf-8")
    with pytest.raises(ConfigError, match="unknown device keys") as exc:
        load_config(base_env(SIM_CONFIG=str(path)))
    assert "not-allowed" not in str(exc.value)


def test_steps_sorted_by_offset_then_file_order(tmp_path: Path) -> None:
    cfg = custom_config(
        tmp_path,
        {
            "durationSeconds": 60,
            "steps": [
                {"at": 10, "room": "vega", "action": "occupancy", "state": "occupied"},
                {"at": 5, "room": "orion", "action": "occupancy", "state": "occupied"},
                {"at": 10, "room": "orion", "action": "occupancy", "state": "vacant"},
            ],
        },
    )
    assert cfg.script is not None
    assert [(s.at, s.room_id) for s in cfg.script.steps] == [(5, "orion"), (10, "vega"), (10, "orion")]


def test_initial_occupancy_validated(tmp_path: Path) -> None:
    doc = json.loads(write_scenario(tmp_path, {"durationSeconds": 60, "steps": [OK_STEP]}).read_text("utf-8"))
    doc["devices"][0]["initialOccupancy"] = "busy"
    path = tmp_path / "bad.json"
    path.write_text(json.dumps(doc), encoding="utf-8")
    with pytest.raises(ConfigError, match="initialOccupancy"):
        load_config(base_env(SIM_CONFIG=str(path)))


# ---- OT-02 / US-007-AC3: timing, determinism, schema validity -----------------------------------
def run_ghost(tmp_path: Path, validator: SchemaValidator, until: float) -> tuple[Runner, Wire, dict[str, TimedClient]]:
    clock = FakeClock()
    runner, wire, clients = make_runner(ghost_config(tmp_path), validator, clock)
    drive(runner, clock, until)
    return runner, wire, clients


TWO_CYCLES = 2 * 720 + 30


@pytest.fixture(scope="module")
def ghost_run(tmp_path_factory: pytest.TempPathFactory, validator) -> tuple[Runner, Wire, dict[str, TimedClient]]:
    """One shared fake-clock run of ghost-booking over two full cycles plus the loop restart."""
    return run_ghost(tmp_path_factory.mktemp("ghost"), validator, until=TWO_CYCLES)


def test_ghost_booking_steps_published_on_time_with_fake_clock(ghost_run) -> None:
    runner, wire, _ = ghost_run
    player = runner.player
    assert player is not None and player.t0 == 0.0
    script = runner.config.script
    assert script is not None
    at_zero = sum(1 for s in script.steps if s.at == 0)
    assert len(player.executed) == 2 * len(script.steps) + at_zero  # two cycles + cycle-2 steps at offset 0
    for record in player.executed:
        step = record.step
        expected = record.cycle * script.duration_seconds + step.at
        assert record.due == expected
        assert 0 <= record.executed_at - expected <= 1.0
        published = [e for e in wire.events if e[0] == record.executed_at and e[1] == step.device_id]
        if step.action == "occupancy":
            assert any(k == TELEMETRY and occ_state(p) == step.state for _, _, k, p, _ in published), step
        elif step.action == "device-offline":
            # retained offline status is the device's last message at that instant
            assert [(k, p["state"], p["reason"], r) for _, _, k, p, r in published][-1:] == [
                (STATUS, "offline", "shutdown", True)
            ]
        else:
            # reconnect: retained online/connect first (a heartbeat round may follow in the same tick)
            assert [(k, p["state"], p["reason"], r) for _, _, k, p, r in published][:1] == [
                (STATUS, "online", "connect", True)
            ]


def test_ghost_booking_repeated_runs_publish_identical_sequence(ghost_run, tmp_path: Path, validator) -> None:
    def signature(wire: Wire) -> list[tuple[Any, ...]]:
        return [
            (t, dev, kind, p.get("state") or occ_state(p), p.get("reason"), p["seq"])
            for t, dev, kind, p, _ in wire.events
        ]

    _, first, _ = ghost_run
    _, second, _ = run_ghost(tmp_path, validator, until=800)  # past the loop restart at 720 s
    first_part = [e for e in signature(first) if e[0] <= 800]
    assert first_part == signature(second)
    assert len(first_part) > 1000


def test_every_ghost_booking_payload_is_schema_valid(ghost_run, validator) -> None:
    _, wire, clients = ghost_run
    for _, _, kind, payload, _ in wire.events:
        assert validator.errors(kind, payload) == [], payload
        assert payload["source"] == "simulated" and payload["deviceId"].startswith("sim-")
        if kind == STATUS and payload["state"] == "online":
            assert payload["sim"] == {"scenario": GHOST, "seed": 42}
    for client in clients.values():
        assert client.will is not None
        assert validator.errors(STATUS, client.will.payload) == []
    kinds = {(k, p.get("reason"), occ_state(p)) for _, _, k, p, _ in wire.events}
    assert (STATUS, "shutdown", None) in kinds and (STATUS, "connect", None) in kinds
    assert {occ_state(p) for _, _, k, p, _ in wire.events if k == TELEMETRY} == {"occupied", "vacant"}


def test_scripted_states_hold_between_steps(ghost_run) -> None:
    _, wire, _ = ghost_run
    telemetry = [(t % 720, d, occ_state(p)) for t, d, k, p, _ in wire.events if k == TELEMETRY]
    assert {s for _, d, s in telemetry if d in ("sim-orion-01", "sim-vega-01")} == {"vacant"}
    assert {s for _, d, s in telemetry if d == "sim-nova-01"} == {"occupied"}
    lyra = [(t, s) for t, d, s in telemetry if d == "sim-lyra-01"]
    assert all(s == ("occupied" if (t // 45) % 2 == 0 else "vacant") for t, s in lyra if t % 45 != 0)


def test_step_log_line_format(tmp_path: Path, validator, caplog) -> None:
    caplog.set_level("INFO")
    run_ghost(tmp_path, validator, until=130)
    assert "scenario step t=+0.0s room=orion action=occupancy state=vacant" in caplog.text
    assert "scenario step t=+120.0s room=polaris action=device-offline mode=graceful" in caplog.text
    assert "test-only-not-a-secret" not in caplog.text


def test_script_waits_for_all_devices_before_t0(tmp_path: Path, validator) -> None:
    """Vega connects late (t = 3 s): T0 = 3 s, every offset shifts by 3 s."""
    clock = FakeClock()
    runner, _, clients = make_runner(ghost_config(tmp_path), validator, clock, late=frozenset({"sim-vega-01"}))
    runner.start()
    for i in range(int(60 / TICK)):
        clock.t = i * TICK
        if clock.t == 3.0:
            clients["sim-vega-01"].simulate_connect()
        runner.tick(clock.t)
    assert runner.player is not None and runner.player.t0 == 3.0
    assert [r.executed_at for r in runner.player.executed if r.step.room_id == "lyra"] == [3.0, 48.0]


def test_real_time_short_scenario_within_one_second(tmp_path: Path, validator) -> None:
    """Wall-clock check (OT-02): a 3 s script driven by ``Runner.run`` with the real monotonic clock."""
    cfg = custom_config(
        tmp_path,
        {
            "durationSeconds": 3,
            "steps": [
                {"at": 0, "room": "orion", "action": "occupancy", "state": "occupied"},
                {"at": 1, "room": "vega", "action": "occupancy", "state": "occupied"},
                {"at": 1.5, "room": "orion", "action": "device-offline"},
                {"at": 2.5, "room": "orion", "action": "device-online"},
                {"at": 2.5, "room": "orion", "action": "occupancy", "state": "vacant"},
            ],
        },
    )
    runner, wire, _ = make_runner(cfg, validator, time.monotonic)
    stop = threading.Event()
    thread = threading.Thread(target=runner.run, args=(stop,))
    thread.start()
    time.sleep(3.5)
    stop.set()
    thread.join(timeout=5)
    assert not thread.is_alive()
    player = runner.player
    assert player is not None and player.t0 is not None and player.finished
    t0 = player.t0
    for step in cfg.script.steps if cfg.script else ():
        times = [
            t
            for t, d, k, p, _ in wire.events
            if d == step.device_id
            and t >= t0 + step.at - 1e-6
            and (
                (step.action == "occupancy" and k == TELEMETRY and occ_state(p) == step.state)
                or (step.action == "device-offline" and p.get("reason") == "shutdown" and p["seq"] > 1)
                or (step.action == "device-online" and p.get("reason") == "connect" and p["seq"] > 1)
            )
        ]
        assert times, step
        assert abs(times[0] - (t0 + step.at)) <= 1.0, (step, times[0] - t0)


# ---- OT-03 / US-007-AC4: device-offline / device-online ----------------------------------------
def test_device_offline_step_stops_only_target_device(ghost_run) -> None:
    _, wire, clients = ghost_run
    polaris = [e for e in wire.events if e[1] == "sim-polaris-01" and e[0] < 400]
    window = [e for e in polaris if 120 < e[0] < 330]
    assert window == []  # zero publishes between device-offline and device-online
    before = [e for e in polaris if e[0] <= 120]
    after = [e for e in polaris if e[0] >= 330]
    assert before[-1][3]["reason"] == "shutdown" and before[-1][4] is True  # retained offline first
    assert after[0][3]["reason"] == "connect"
    all_polaris = [e for e in wire.events if e[1] == "sim-polaris-01"]
    will = clients["sim-polaris-01"].will
    assert will is not None
    # same bootId across both outages (cycle 0 and the loop restart into cycle 1)
    assert {e[3]["bootId"] for e in all_polaris} == {will.payload["bootId"]}
    seqs = [e[3]["seq"] for e in all_polaris]
    assert seqs == list(range(1, len(seqs) + 1))  # seq continues across outages and loop restarts
    second_window = [e for e in all_polaris if 720 + 120 < e[0] < 720 + 330]
    assert second_window == []
    calls = clients["sim-polaris-01"].calls
    assert calls.count("disconnect") == 2 and calls.count("connect_async") == 3  # one outage per cycle
    assert calls.count("will_set") == 3  # LWT re-registered (same bootId) before every reconnect
    for other in DEVICE_IDS:
        if other != "sim-polaris-01":
            assert in_polaris_window(wire, other)  # others keep publishing during the window


def in_polaris_window(wire: Wire, device_id: str) -> list[Any]:
    return [e for e in wire.events if e[1] == device_id and 120 < e[0] < 330]


def test_health_ignores_intentionally_offline_device(tmp_path: Path, validator) -> None:
    clock = FakeClock()
    cfg = ghost_config(tmp_path)
    runner, _, _ = make_runner(cfg, validator, clock)
    drive(runner, clock, 125)
    polaris = next(d for d in runner.devices if d.device_id == "sim-polaris-01")
    assert polaris.script_offline
    cfg.health_file.unlink(missing_ok=True)
    assert runner.heartbeat_round() is True
    assert cfg.health_file.exists()


def test_silent_offline_keeps_session_and_suppresses_reconnect_status(tmp_path: Path, validator) -> None:
    clock = FakeClock()
    cfg = custom_config(
        tmp_path,
        {
            "durationSeconds": 60,
            "steps": [
                {"at": 10, "room": "orion", "action": "device-offline", "mode": "silent"},
                {"at": 40, "room": "orion", "action": "device-online"},
            ],
        },
    )
    runner, wire, clients = make_runner(cfg, validator, clock)
    drive(runner, clock, 20)
    client = clients["sim-orion-01"]
    client.simulate_disconnect()
    client.simulate_connect()  # paho auto-reconnect during the silent window: must stay silent
    for i in range(int(20 / TICK) + 1, int(60 / TICK)):
        clock.t = i * TICK
        runner.tick(clock.t)
    orion = [e for e in wire.events if e[1] == "sim-orion-01"]
    assert [e for e in orion if 10 < e[0] < 40] == []
    assert "disconnect" not in client.calls  # session kept
    resumed = [e for e in orion if e[0] >= 40]
    assert (resumed[0][0], resumed[0][3]["state"], resumed[0][3]["reason"]) == (40.0, "online", "heartbeat")
    assert len({e[3]["bootId"] for e in orion}) == 1


def test_reboot_online_starts_new_boot_id_and_seq(tmp_path: Path, validator) -> None:
    clock = FakeClock()
    cfg = custom_config(
        tmp_path,
        {
            "durationSeconds": 60,
            "steps": [
                {"at": 10, "room": "orion", "action": "device-offline"},
                {"at": 20, "room": "orion", "action": "device-online", "reboot": True},
            ],
        },
    )
    runner, wire, clients = make_runner(cfg, validator, clock)
    runner.start()
    old_boot = runner.devices[0].factory.boot_id
    for i in range(int(30 / TICK)):
        clock.t = i * TICK
        runner.tick(clock.t)
    orion = [e for e in wire.events if e[1] == "sim-orion-01"]
    after = [e[3] for e in orion if e[0] >= 20]
    new_boot = after[0]["bootId"]
    assert new_boot != old_boot
    assert (after[0]["reason"], after[0]["seq"]) == ("connect", 1)
    assert all(p["bootId"] == new_boot for p in after)
    will = clients["sim-orion-01"].will
    assert will is not None and will.payload["bootId"] == new_boot and will.payload["seq"] == 0
    assert validator.errors(STATUS, will.payload) == []


def test_non_repeating_script_holds_last_state(tmp_path: Path, validator) -> None:
    clock = FakeClock()
    cfg = custom_config(
        tmp_path,
        {"durationSeconds": 10, "steps": [{"at": 5, "room": "orion", "action": "occupancy", "state": "unknown"}]},
    )
    runner, wire, _ = make_runner(cfg, validator, clock)
    drive(runner, clock, 60)
    assert runner.player is not None and runner.player.finished and len(runner.player.executed) == 1
    orion = [(t, p) for t, d, k, p, _ in wire.events if d == "sim-orion-01" and k == TELEMETRY]
    assert {occ_state(p) for t, p in orion if t < 5} == {"vacant"}  # initialOccupancy default
    late = [p for t, p in orion if t >= 5]
    assert len(late) > 5 and {occ_state(p) for p in late} == {"unknown"}
    assert all(p["occupancy"]["confidence"] == 0.0 and validator.errors(TELEMETRY, p) == [] for p in late)


def test_scripted_offline_device_shutdown_does_not_publish_twice(tmp_path: Path, validator) -> None:
    runner, wire, _ = run_ghost(tmp_path, validator, until=200)
    runner.shutdown()
    polaris = [e for e in wire.events if e[1] == "sim-polaris-01"]
    assert [e[3].get("reason") for e in polaris].count("shutdown") == 1
