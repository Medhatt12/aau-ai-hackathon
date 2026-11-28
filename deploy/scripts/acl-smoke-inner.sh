#!/bin/sh
# SpacePulse broker ACL smoke test - INNER part.
# Runs inside the broker container (podman exec), connecting to 127.0.0.1:1883,
# and reads the credentials from the container environment, so no secret ever
# touches the host shell. Invoked by deploy/scripts/acl-smoke.(ps1|sh).
# SEC-REQ-13 / ADR-0006 / US-008 ACL checks (a)-(e). Exit 0 = all PASS.
set -u

H=127.0.0.1
T=spacepulse/v1/aau/devices
WAIT=${ACL_SMOKE_WAIT:-4}
NONCE="$(date +%s)-$$"
W=$(mktemp -d)
trap 'rm -rf "$W"' EXIT
BE_PW=${MQTT_BACKEND_PASSWORD:-}
A_PW=${MQTT_DEVICE_PASSWORD_SIM_ORION_01:-}
B_PW=${MQTT_DEVICE_PASSWORD_SIM_VEGA_01:-}
A=sim-orion-01
B=sim-vega-01
# NOTE: the broker forces client id = username (use_username_as_clientid). The
# outer script therefore stops the live backend/simulator first, and every step
# below uses each username for at most ONE live connection at a time.

pass=0; fail=0
ok() { echo "PASS $*"; pass=$((pass + 1)); }
ko() { echo "FAIL $*"; fail=$((fail + 1)); }
[ -n "$BE_PW" ] && [ -n "$A_PW" ] && [ -n "$B_PW" ] || { echo "FAIL credentials not present in broker environment"; exit 1; }

# --- (a) anonymous / bad credentials refused -------------------------------
if mosquitto_pub -h $H -t "$T/$A/status" -m "anon-$NONCE" -q 1 >"$W/a.out" 2>&1; then
  ko "(a) anonymous publish connect was ACCEPTED"
else
  ok "(a) anonymous connect refused ($(head -n1 "$W/a.out"))"
fi
if mosquitto_sub -h $H -t "$T/#" -C 1 -W 2 >"$W/a2.out" 2>&1; then
  ko "(a) anonymous subscribe connect was ACCEPTED"
else
  ok "(a) anonymous subscribe refused"
fi
if mosquitto_pub -h $H -u "$A" -P "wrong-$NONCE" -t "$T/$A/status" -m x -q 1 >"$W/a3.out" 2>&1; then
  ko "(a) wrong password for $A was ACCEPTED"
else
  ok "(a) wrong password refused"
fi

# --- (b) (c) (e) backend subscriber on +/status, +/telemetry, +/ack ---------
mosquitto_sub -h $H -u spacepulse-backend -P "$BE_PW" -v -q 1 \
  -t "$T/+/status" -t "$T/+/telemetry" -t "$T/+/ack" -W "$WAIT" >"$W/be.out" 2>&1 &
be_pid=$!
sleep 1
mosquitto_pub -h $H -u "$A" -P "$A_PW" -q 1 -t "$T/$A/status"    -m "b-own-status-$NONCE"  >/dev/null 2>&1 || true
mosquitto_pub -h $H -u "$A" -P "$A_PW" -q 1 -t "$T/$A/telemetry" -m "e-own-telem-$NONCE"   >/dev/null 2>&1 || true
mosquitto_pub -h $H -u "$A" -P "$A_PW" -q 1 -t "$T/$B/telemetry" -m "c-foreign-telem-$NONCE" >/dev/null 2>&1 || true
mosquitto_pub -h $H -u "$A" -P "$A_PW" -q 1 -t "$T/$B/status"    -m "c-foreign-status-$NONCE" >/dev/null 2>&1 || true
wait $be_pid 2>/dev/null || true

grep -q "^$T/$A/status b-own-status-$NONCE\$" "$W/be.out" \
  && ok "(b) $A -> own status delivered to backend (+/status)" \
  || ko "(b) $A -> own status NOT delivered to backend"
grep -q "^$T/$A/telemetry e-own-telem-$NONCE\$" "$W/be.out" \
  && ok "(e) backend reads +/telemetry ($A own telemetry delivered)" \
  || ko "(e) backend did NOT receive $A telemetry on +/telemetry"
grep -q "c-foreign-telem-$NONCE" "$W/be.out" \
  && ko "(c) $A -> $B/telemetry was DELIVERED (spoofing possible)" \
  || ok "(c) $A -> $B/telemetry not delivered within ${WAIT}s"
grep -q "c-foreign-status-$NONCE" "$W/be.out" \
  && ko "(c) $A -> $B/status was DELIVERED (spoofing possible)" \
  || ok "(c) $A -> $B/status not delivered within ${WAIT}s"

# --- (d) device cannot receive another device's cmd; owner does -------------
# The broker runs with use_username_as_clientid (SEC-03): two live connections
# with the same username would kick each other. So the two concurrent
# subscribers use DIFFERENT usernames: $A tries to read $B/cmd, and $B itself
# is the control subscriber on its own cmd. One publish feeds both.
mosquitto_sub -h $H -u "$A" -P "$A_PW" -v -q 1 -t "$T/$B/cmd" -W "$WAIT" >"$W/d.out" 2>&1 &
d_pid=$!
mosquitto_sub -h $H -u "$B" -P "$B_PW" -v -q 1 -t "$T/$B/cmd" -W "$WAIT" >"$W/dc.out" 2>&1 &
dc_pid=$!
sleep 1
mosquitto_pub -h $H -u spacepulse-backend -P "$BE_PW" -q 1 -t "$T/$B/cmd" -m "d-cmd-$NONCE" >/dev/null 2>&1 || true
wait $d_pid 2>/dev/null || true
wait $dc_pid 2>/dev/null || true

grep -q "d-cmd-$NONCE" "$W/d.out" \
  && ko "(d) $A RECEIVED $B/cmd" \
  || ok "(d) $A cannot receive $B/cmd"
grep -q "d-cmd-$NONCE" "$W/dc.out" \
  && ok "(d) control: $B receives own cmd (backend may write +/cmd)" \
  || ko "(d) control: $B did NOT receive own cmd"

# --- extra: devices have no $SYS access -------------------------------------
mosquitto_sub -h $H -u "$A" -P "$A_PW" -t '$SYS/broker/uptime' -C 1 -W 2 >"$W/sys.out" 2>&1
if grep -q '^[0-9]' "$W/sys.out"; then ko "(x) $A can read \$SYS"; else ok "(x) $A cannot read \$SYS"; fi

echo "ACL smoke: $pass passed, $fail failed"
[ "$fail" -eq 0 ]
