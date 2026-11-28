# SpacePulse device simulator (Python). Build context: repository root (see .containerignore).
#   podman build -f deploy/simulator.Containerfile -t localhost/spacepulse-simulator:dev .
ARG PYTHON_IMAGE=docker.io/library/python:3.14-slim
FROM ${PYTHON_IMAGE}
ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PIP_NO_CACHE_DIR=1 \
    PIP_DISABLE_PIP_VERSION_CHECK=1
WORKDIR /app
# Direct dependencies are pinned in pyproject.toml (paho-mqtt 2.1.0, jsonschema 4.26.0).
COPY src/simulator/pyproject.toml src/simulator/README.md ./
COPY src/simulator/src ./src
RUN pip install --no-compile . && rm -rf /app/src /app/build
COPY src/simulator/scenarios ./scenarios
# Contract schemas: single source of truth, copied at build time.
COPY docs/architecture/contracts/schemas ./schemas
ENV SIM_SCHEMA_DIR=/app/schemas \
    SIM_CONFIG=/app/scenarios/baseline-6-rooms.json \
    SIM_HEALTH_FILE=/tmp/spacepulse-sim.heartbeat \
    SIM_MQTT_HOST=broker \
    SIM_MQTT_PORT=1883
# Non-root (no home directory needed; writes only the health file in /tmp).
USER 10001:10001
HEALTHCHECK --interval=10s --timeout=5s --start-period=15s --retries=3 \
    CMD ["python", "-m", "spacepulse_simulator.health"]
CMD ["python", "-m", "spacepulse_simulator"]
