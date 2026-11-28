# SpacePulse frontend: Angular build -> nginx-unprivileged (SPA + reverse proxy to backend).
# Build context: repository root (see .containerignore).
#   podman build -f deploy/frontend.Containerfile -t localhost/spacepulse-frontend:dev .
ARG NODE_IMAGE=docker.io/library/node:24.22.3-slim
# Pinned exact tag + digest (resolved from local pull, nginx 1.29.8, 2026-11-27).
ARG NGINX_IMAGE=docker.io/nginxinc/nginx-unprivileged:1.29.8-alpine@sha256:8059701048a6cc7d64e8ab2812a44be70161bfa9ecfc01d69e95b8ff2a648705

FROM ${NODE_IMAGE} AS build
ENV NG_CLI_ANALYTICS=false \
    CI=true \
    npm_config_fund=false \
    npm_config_audit=false \
    npm_config_update_notifier=false \
    NODE_OPTIONS=--max-old-space-size=1536
WORKDIR /app
# Dependency layer (cached until package*.json change); exact versions from the lock file.
COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN npm ci
COPY src/frontend/ ./
RUN npx ng build --configuration production

FROM ${NGINX_IMAGE} AS runtime
# The image entrypoint renders /etc/nginx/templates/*.template into /etc/nginx/conf.d/.
ENV NGINX_ENTRYPOINT_LOCAL_RESOLVERS=1 \
    NGINX_ENTRYPOINT_QUIET_LOGS=1
COPY deploy/nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /app/dist/spacepulse/browser /usr/share/nginx/html
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=5s --retries=3 \
    CMD ["wget", "-q", "-O", "/dev/null", "http://127.0.0.1:8080/"]
