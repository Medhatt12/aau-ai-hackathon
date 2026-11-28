#!/bin/sh
# SpacePulse broker entrypoint: generate Mosquitto passwd + acl inside the
# container from environment variables, then exec mosquitto.
#
# - Runs as the unprivileged mosquitto user (uid 1883); no host tooling needed.
# - Output goes to /mosquitto/generated (tmpfs): never on the host, never in git.
# - Fails fast if any required password is missing/empty. Never prints secrets.
set -eu
umask 077

SRC_DIR=/spacepulse/mosquitto
OUT_DIR=/mosquitto/generated
PASSWD_FILE="$OUT_DIR/passwd"
ACL_FILE="$OUT_DIR/acl"

log() { echo "spacepulse-broker-init: $*"; }
fail() { echo "spacepulse-broker-init: ERROR: $*" >&2; exit 1; }

# device id -> env var name, e.g. sim-orion-01 -> MQTT_DEVICE_PASSWORD_SIM_ORION_01
device_var() { echo "MQTT_DEVICE_PASSWORD_$(echo "$1" | tr 'a-z-' 'A-Z_')"; }

get_var() { eval "printf '%s' \"\${$1:-}\""; }

[ -r "$SRC_DIR/devices.txt" ] || fail "missing $SRC_DIR/devices.txt"
[ -r "$SRC_DIR/acl.template" ] || fail "missing $SRC_DIR/acl.template"
mkdir -p "$OUT_DIR"
[ -w "$OUT_DIR" ] || fail "$OUT_DIR is not writable"

DEVICES=$(grep -v '^[[:space:]]*#' "$SRC_DIR/devices.txt" | tr -d '\r' | grep -v '^[[:space:]]*$' || true)
[ -n "$DEVICES" ] || fail "no device ids in devices.txt"

# Collect (username, variable) pairs and check all before writing anything.
PAIRS="spacepulse-backend:MQTT_BACKEND_PASSWORD spacepulse-health:MQTT_HEALTH_PASSWORD"
for d in $DEVICES; do
  case "$d" in
    *[!a-z0-9-]*) fail "invalid device id '$d' (allowed: a-z 0-9 -)";;
  esac
  PAIRS="$PAIRS $d:$(device_var "$d")"
done

missing=""
for p in $PAIRS; do
  var=${p#*:}
  [ -n "$(get_var "$var")" ] || missing="$missing $var"
done
[ -z "$missing" ] || fail "required environment variable(s) empty or unset:$missing (create .env with deploy/scripts/new-env.ps1|sh)"

: > "$PASSWD_FILE"
count=0
for p in $PAIRS; do
  user=${p%%:*}
  var=${p#*:}
  mosquitto_passwd -b "$PASSWD_FILE" "$user" "$(get_var "$var")" >/dev/null 2>&1 \
    || fail "mosquitto_passwd failed for user $user"
  count=$((count + 1))
done
tr -d '\r' < "$SRC_DIR/acl.template" > "$ACL_FILE"
chmod 0600 "$PASSWD_FILE" "$ACL_FILE"
log "generated passwd ($count users) and acl in $OUT_DIR"

# Start the broker with a clean environment so PID 1 does not carry the
# plaintext passwords (they remain in the container config for the healthcheck).
exec env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin /usr/sbin/mosquitto -c "$SRC_DIR/mosquitto.conf"
