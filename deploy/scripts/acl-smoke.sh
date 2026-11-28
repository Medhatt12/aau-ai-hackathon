#!/bin/sh
# Automated broker ACL smoke test against the running compose broker (SEC-REQ-13).
# See acl-smoke.ps1 for the list of checks. Exit 0 only if every check passes.
# Usage: sh deploy/scripts/acl-smoke.sh [-p project] [-n]   (-n: skip network client check)
# Env: CONTAINER_RUNTIME (default podman)
set -eu

project=spacepulse
net_client=1
rt="${CONTAINER_RUNTIME:-podman}"
while getopts "p:n" opt; do
  case "$opt" in
    p) project=$OPTARG ;;
    n) net_client=0 ;;
    *) echo "usage: $0 [-p project] [-n]" >&2; exit 2 ;;
  esac
done

script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ctr=$($rt ps --filter "label=com.docker.compose.project=$project" --filter label=com.docker.compose.service=broker \
  --filter status=running --format '{{.Names}}' | head -n1)
[ -n "$ctr" ] || { echo "FAIL broker container of project '$project' is not running" >&2; exit 1; }
echo "Broker container: $ctr"

# use_username_as_clientid (SEC-03): the smoke logs in as spacepulse-backend,
# sim-orion-01 and sim-vega-01, which would kick (and be kicked by) the live
# backend/simulator. Stop them for the test and start them again on exit.
quiesced=""
if [ "${ACL_SMOKE_NO_QUIESCE:-0}" != 1 ]; then
  for svc in simulator backend; do
    n=$($rt ps --filter "label=com.docker.compose.project=$project" --filter "label=com.docker.compose.service=$svc" \
      --filter status=running --format '{{.Names}}' | head -n1)
    [ -n "$n" ] && quiesced="$n $quiesced"
  done
  if [ -n "$quiesced" ]; then
    echo "Stopping for the smoke (same MQTT usernames): $quiesced"
    # shellcheck disable=SC2086
    $rt stop -t 10 $quiesced >/dev/null
    # shellcheck disable=SC2086
    trap '$rt start $quiesced >/dev/null; echo "Restarted: $quiesced"' EXIT
  fi
fi

rc=0
tr -d '\r' < "$script_dir/acl-smoke-inner.sh" | $rt exec -i "$ctr" sh -s || rc=$?

if [ "$net_client" = 1 ]; then
  image=$($rt inspect --format '{{.ImageName}}' "$ctr")
  net=$($rt inspect --format '{{range $k, $v := .NetworkSettings.Networks}}{{$k}} {{end}}' "$ctr" | awk '{print $1}')
  if out=$($rt run --rm --network "$net" "$image" mosquitto_pub -h broker -p 1883 \
      -t spacepulse/v1/aau/devices/sim-orion-01/status -m anon -q 1 2>&1); then
    echo "FAIL (a) anonymous connect from client container on network '$net' ACCEPTED"; rc=1
  else
    echo "PASS (a) anonymous connect from client container on network '$net' to broker:1883 refused ($(echo "$out" | head -n1))"
  fi
fi

if [ "$rc" -eq 0 ]; then echo "ACL SMOKE: ALL PASS"; else echo "ACL SMOKE: FAILED"; fi
exit "$rc"
