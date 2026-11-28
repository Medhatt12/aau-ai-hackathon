#!/bin/sh
# Single start command for the SpacePulse stack: build, start, wait until healthy.
# - First runs deploy/scripts/check-image-pins.sh (abort if an external image is not
#   digest-pinned, SEC-REQ-24).
# - Uses --env-file <repo>/.env if that file exists (only its existence is checked;
#   create it once with deploy/scripts/new-env.sh). Otherwise the process env must
#   hold every required secret (checked below, values never printed).
# - `build`, then `up -d --force-recreate` (plain `up -d` with --no-build; DEF-002)
#   bounded by START_TIMEOUT (on expiry: status + exit 1),
#   then deploy/scripts/wait-healthy.sh (never `up --wait`, ADR-0002).
# - Prints `start X s, builds Y s, total Z s`; the 90 s budget (US-001-AC1) applies
#   to `start` (`up` -> all healthy) only; a warning is printed when it is exceeded.
# Usage: sh deploy/scripts/start.sh [--no-build]
# Env: COMPOSE (default podman-compose), START_TIMEOUT (default 90; bounds `up -d`
#      and, separately, the health wait)
set -eu

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
repo_root=$(CDPATH= cd -- "$script_dir/../.." && pwd)
compose_file="$repo_root/deploy/compose.yaml"
env_file="$repo_root/.env"
compose="${COMPOSE:-podman-compose}"
timeout="${START_TIMEOUT:-90}"
build="--build"
# DEF-002: after a build, `up -d` would keep running containers on the old image.
recreate="--force-recreate"
if [ "${1:-}" = "--no-build" ]; then build=""; recreate=""; fi

# SEC-T07-01: fail fast if any external image is not digest-pinned (SEC-REQ-24).
if ! pin_out=$(sh "$script_dir/check-image-pins.sh" 2>&1); then
  printf '%s\n' "$pin_out" >&2
  echo "Aborting start: base image(s) not pinned by @sha256 digest (see deploy/README.md)." >&2
  exit 1
fi
printf '%s\n' "$pin_out" | tail -n 1

required="MQTT_BACKEND_PASSWORD MQTT_HEALTH_PASSWORD
MQTT_DEVICE_PASSWORD_SIM_ORION_01 MQTT_DEVICE_PASSWORD_SIM_VEGA_01 MQTT_DEVICE_PASSWORD_SIM_LYRA_01
MQTT_DEVICE_PASSWORD_SIM_NOVA_01 MQTT_DEVICE_PASSWORD_SIM_POLARIS_01 MQTT_DEVICE_PASSWORD_SIM_CYGNUS_01
SPACEPULSE_DEMO_PASSWORD_EMMA SPACEPULSE_DEMO_PASSWORD_BEN SPACEPULSE_DEMO_PASSWORD_FELIX"

if [ -f "$env_file" ]; then
  echo "Using env file: $env_file"
  set -- -f "$compose_file" --env-file "$env_file"
else
  echo "No .env found - using the process environment."
  missing=""
  for v in $required; do
    eval "val=\${$v:-}"
    # shellcheck disable=SC2154
    [ -n "$val" ] || missing="$missing $v"
  done
  if [ -n "$missing" ]; then
    echo "Missing required variable(s):$missing" >&2
    echo "Create .env once with: sh deploy/scripts/new-env.sh" >&2
    exit 2
  fi
  set -- -f "$compose_file"
fi

start=$(date +%s)
# Build first (unbounded: cold builds take minutes), then bound `up -d` by
# START_TIMEOUT (CR-11): `up` waits for each depends_on: service_healthy in order.
if [ -n "$build" ]; then
  "$compose" "$@" build || { echo "podman-compose build failed" >&2; exit 1; }
fi
# DEF-001 / CR-T07-03: the 90 s start budget (US-001-AC1) is measured from here
# (`up` -> all healthy); builds are reported separately.
build_s=$(( $(date +%s) - start ))
start_up=$(date +%s)
timing() {
  now=$(date +%s)
  echo "start $(( now - start_up )) s, builds ${build_s} s, total $(( now - start )) s"
}
up_timed_out() {
  echo "podman-compose up did not finish within ${timeout} s - aborted. Current status:" >&2
  sh "$script_dir/wait-healthy.sh" -p spacepulse -t 0 || true
  echo "Inspect: podman ps -a; podman logs --tail 100 <name>  (stop with: sh deploy/scripts/stop.sh)" >&2
  exit 1
}
rc=0
if command -v timeout >/dev/null 2>&1; then
  # shellcheck disable=SC2086 # $recreate is empty or one word
  timeout -k 5 "$timeout" "$compose" "$@" up -d $recreate || rc=$?
  # GNU timeout: 124 (137 after -k KILL); busybox timeout: 143 (SIGTERM).
  if [ "$rc" -eq 124 ] || [ "$rc" -eq 137 ] || [ "$rc" -eq 143 ]; then up_timed_out; fi
else
  # No coreutils/busybox `timeout` (e.g. stock macOS): background + watchdog.
  marker=$(mktemp)
  # shellcheck disable=SC2086 # $recreate is empty or one word
  "$compose" "$@" up -d $recreate &
  up_pid=$!
  ( sleep "$timeout"; if kill -TERM "$up_pid" 2>/dev/null; then echo x > "$marker"; fi ) &
  wd_pid=$!
  wait "$up_pid" || rc=$?
  kill "$wd_pid" 2>/dev/null || true
  if [ -s "$marker" ]; then rm -f "$marker"; up_timed_out; fi
  rm -f "$marker"
fi
[ "$rc" -eq 0 ] || { echo "podman-compose up failed (exit $rc)" >&2; exit 1; }
rc=0
sh "$script_dir/wait-healthy.sh" -p spacepulse -t "$timeout" || rc=$?
t=$(timing)
if [ "$rc" -eq 0 ]; then
  echo "SpacePulse is up ($t): http://localhost:8080"
  # FEAT-014: panel in manual mode (default; not started when SIM_SCENARIO is set).
  # The camera bridge is never started here (US-035-AC8, BR-030a).
  # REV-FEAT-014-c1-F07: .env is deliberately not read here (secrets), so the line is a note, not a probe.
  echo "Control panel (SIMULATED, loopback only): http://localhost:8090 (manual mode only - not started when SIM_SCENARIO is set)"
else
  echo "SpacePulse did not become healthy ($t). Inspect: podman ps -a; podman logs --tail 100 <name>" >&2
fi
# CR-T07-06 parity: warn when the start phase exceeds the 90 s budget.
if [ $(( $(date +%s) - start_up )) -gt 90 ]; then
  echo "WARNING: start phase exceeds the 90 s start budget (US-001-AC1)." >&2
fi
[ "$rc" -eq 0 ] || exit 1
