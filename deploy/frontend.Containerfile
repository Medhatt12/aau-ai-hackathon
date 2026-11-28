# SpacePulse frontend: Angular build -> nginx-unprivileged (SPA + reverse proxy to backend).
# Build context: repository root (see .containerignore).
#   podman build -f deploy/frontend.Containerfile -t localhost/spacepulse-frontend:dev .
# Base images pinned by multi-arch index digest (SEC-REQ-24 / SEC-09; resolved 2026-11-28
# via `podman manifest inspect`): node 24.22.3, nginx 1.29.8 (alpine).
ARG NODE_IMAGE=docker.io/library/node:24.22.3-slim@sha256:873f586f3794f52281bd039bf02c048a0be08fde619338f9941bad1eb6b34530
ARG NGINX_IMAGE=docker.io/nginxinc/nginx-unprivileged:1.29.8-alpine@sha256:0c79d56aee561a1d81c63f00eee5fb5fe29279560cdc55e91425133104c7fbe6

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
# SEC-T07-03: drop the stock nginx error page (not referenced by our config; avoids
# revealing the server type). Root only for this rm; back to the base image's uid 101.
USER 0
RUN rm -f /usr/share/nginx/html/50x.html
USER 101
COPY --from=build /app/dist/spacepulse/browser /usr/share/nginx/html
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=5s --retries=3 \
    CMD ["wget", "-q", "-O", "/dev/null", "http://127.0.0.1:8080/"]
