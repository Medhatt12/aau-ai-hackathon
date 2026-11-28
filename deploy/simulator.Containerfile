# SpacePulse device simulator (Python). Build context: repository root (see .containerignore).
#   podman build -f deploy/simulator.Containerfile -t localhost/spacepulse-simulator:dev .
# Pinned by multi-arch index digest (SEC-REQ-24 / SEC-09; resolved 2026-11-28 via
# `podman manifest inspect`): Python 3.14.10 (Debian slim).
ARG PYTHON_IMAGE=docker.io/library/python:3.14-slim@sha256:f57c4c23b985d95deea5bc5249e2f9c8a512b4cc9d5d3fd31900cbd2f5f0a604
FROM ${PYTHON_IMAGE}
ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1 \
    PIP_DISABLE_PIP_VERSION_CHECK=1
WORKDIR /app
# Direct dependencies are pinned in pyproject.toml (paho-mqtt 2.1.0, jsonschema 4.26.0).
# SR-PNL-09: runtime deps only (no [dev] extra) - NO ultralytics/opencv/torch/camera code
# in this image. The camera bridge lives in tools/camera-bridge (host venv only) and is
# outside the build context (.containerignore allow-list).
COPY src/simulator/pyproject.toml src/simulator/README.md ./
# The whole package tree incl. the FEAT-014 control-panel static files; they are installed
# into site-packages as package data ([tool.setuptools.package-data] in pyproject.toml),
# so removing /app/src afterwards is safe.
COPY src/simulator/src ./src
RUN pip install --no-compile . && rm -rf /app/src /app/build
# All bundled scenarios (baseline-6-rooms, ghost-booking, ...) -> /app/scenarios.
COPY src/simulator/scenarios ./scenarios
# Contract schemas: single source of truth, copied at build time.
COPY docs/architecture/contracts/schemas ./schemas
# SIM_SCENARIO (bundled name, set by compose) wins over SIM_CONFIG (image fallback).
ENV SIM_SCHEMA_DIR=/app/schemas \
    SIM_SCENARIO_DIR=/app/scenarios \
    SIM_CONFIG=/app/scenarios/baseline-6-rooms.json \
    SIM_HEALTH_FILE=/tmp/spacepulse-sim.heartbeat \
    SIM_MQTT_HOST=broker \
    SIM_MQTT_PORT=1883
# FEAT-014 control panel (manual mode). The simulator binds 127.0.0.1 by default
# (REV-FEAT-014-c1-F01); inside the container it must bind 0.0.0.0 so that the compose port
# publish can reach it. Host exposure is controlled ONLY by the compose publish, which stays the
# literal "127.0.0.1:8090:8090" (SR-PNL-01 / ARCH-DEC-ITER03-10) - not a compose variable.
ENV SIM_PANEL_BIND=0.0.0.0
# Documentation only (EXPOSE publishes nothing).
EXPOSE 8090
# Non-root (no home directory needed; writes only the health file in /tmp).
USER 10001:10001
HEALTHCHECK --interval=10s --timeout=5s --start-period=15s --retries=3 \
    CMD ["python", "-m", "spacepulse_simulator.health"]
CMD ["python", "-m", "spacepulse_simulator"]
