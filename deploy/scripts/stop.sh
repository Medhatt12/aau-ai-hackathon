#!/bin/sh
# Stop and remove the SpacePulse stack containers (named volumes are kept).
# Usage: sh deploy/scripts/stop.sh [-v]   (-v: also delete the project's volumes)
# Env: COMPOSE (default podman-compose)
set -eu
script_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
compose="${COMPOSE:-podman-compose}"
if [ "${1:-}" = "-v" ]; then
  exec "$compose" -f "$script_dir/../compose.yaml" down -v
fi
exec "$compose" -f "$script_dir/../compose.yaml" down
