#!/bin/sh
# Poll until every container of the compose project is healthy (ADR-0002: do not
# use `up --wait`). Optionally also wait for HTTP URLs (curl) to return 2xx.
#
# Usage: sh deploy/scripts/wait-healthy.sh [-p project] [-t timeout_s] [URL ...]
#   defaults: project=spacepulse, timeout=90 (US-001-AC1)
# Env: CONTAINER_RUNTIME (default podman)
set -eu

project=spacepulse
timeout=90
interval=2
rt="${CONTAINER_RUNTIME:-podman}"

while getopts "p:t:i:" opt; do
  case "$opt" in
    p) project=$OPTARG ;;
    t) timeout=$OPTARG ;;
    i) interval=$OPTARG ;;
    *) echo "usage: $0 [-p project] [-t timeout_s] [URL ...]" >&2; exit 2 ;;
  esac
done
shift $((OPTIND - 1))

start=$(date +%s)
last=""
while :; do
  now=$(date +%s); elapsed=$((now - start))
  names=$($rt ps -a --filter "label=com.docker.compose.project=$project" --format '{{.Names}}' 2>/dev/null || true)
  summary=""; total=0; notready=""
  for n in $names; do
    total=$((total + 1))
    s=$($rt inspect --format '{{.State.Status}}|{{if .State.Health}}{{.State.Health.Status}}{{end}}' "$n" 2>/dev/null || echo "missing|")
    state=${s%%|*}; health=${s#*|}
    if [ -n "$health" ]; then ok=$([ "$health" = healthy ] && echo 1 || echo 0); else health=none; ok=$([ "$state" = running ] && echo 1 || echo 0); fi
    summary="$summary $n=$state/$health"
    [ "$ok" = 1 ] || notready="$notready $n($state/$health)"
  done
  for u in "$@"; do
    code=$(curl -s -o /dev/null -m 3 -w '%{http_code}' "$u" 2>/dev/null || true)
    summary="$summary $u=${code:-000}"
    case "$code" in 2??) ;; *) notready="$notready $u(${code:-000})" ;; esac
  done
  [ -n "$summary" ] || summary=" no containers for project '$project'"
  if [ "$summary" != "$last" ]; then echo "[${elapsed}s]$summary"; last=$summary; fi

  if [ "$total" -gt 0 ] && [ -z "$notready" ]; then
    echo "All $total container(s)$([ $# -gt 0 ] && echo " and $# URL(s)") healthy after ${elapsed} s."
    exit 0
  fi
  if [ "$elapsed" -ge "$timeout" ]; then
    echo "TIMEOUT after ${elapsed} s (limit ${timeout} s). Not ready:${notready:- (no containers)}" >&2
    echo "Inspect with: $rt logs <container>" >&2
    exit 1
  fi
  sleep "$interval"
done
