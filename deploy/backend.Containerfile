# SpacePulse backend (.NET 10 modular monolith). Build context: repository root
# (schemas are linked from docs/architecture/contracts/schemas). See .containerignore.
#   podman build -f deploy/backend.Containerfile -t localhost/spacepulse-backend:dev .
ARG SDK_IMAGE=mcr.microsoft.com/dotnet/sdk:10.0
ARG RUNTIME_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0

FROM ${SDK_IMAGE} AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
WORKDIR /repo

# 1) Restore layer: only project/lock/props files (cached until dependencies change).
COPY src/backend/global.json src/backend/nuget.config src/backend/Directory.Build.props src/backend/Directory.Packages.props src/backend/
COPY src/backend/SpacePulse.BuildingBlocks/SpacePulse.BuildingBlocks.csproj src/backend/SpacePulse.BuildingBlocks/packages.lock.json src/backend/SpacePulse.BuildingBlocks/
COPY src/backend/Modules/SpacePulse.Modules.Identity/SpacePulse.Modules.Identity.csproj src/backend/Modules/SpacePulse.Modules.Identity/packages.lock.json src/backend/Modules/SpacePulse.Modules.Identity/
COPY src/backend/Modules/SpacePulse.Modules.Rooms/SpacePulse.Modules.Rooms.csproj src/backend/Modules/SpacePulse.Modules.Rooms/packages.lock.json src/backend/Modules/SpacePulse.Modules.Rooms/
COPY src/backend/Modules/SpacePulse.Modules.DeviceIntegration/SpacePulse.Modules.DeviceIntegration.csproj src/backend/Modules/SpacePulse.Modules.DeviceIntegration/packages.lock.json src/backend/Modules/SpacePulse.Modules.DeviceIntegration/
COPY src/backend/SpacePulse.Host/SpacePulse.Host.csproj src/backend/SpacePulse.Host/packages.lock.json src/backend/SpacePulse.Host/
# Locked mode: fail if packages.lock.json does not match (SEC-REQ-23, deterministic builds).
RUN dotnet restore src/backend/SpacePulse.Host/SpacePulse.Host.csproj --locked-mode

# 2) Sources + contract schemas (single source of truth, linked by the csproj).
COPY docs/architecture/contracts/schemas docs/architecture/contracts/schemas
COPY src/backend src/backend
RUN dotnet publish src/backend/SpacePulse.Host/SpacePulse.Host.csproj \
        -c Release -o /app --no-restore -p:UseAppHost=false

FROM ${RUNTIME_IMAGE} AS runtime
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    ConnectionStrings__SpacePulse="Data Source=/data/spacepulse.db"
# SQLite lives on a named volume at /data; pre-create it owned by the non-root app
# user so a fresh volume inherits the ownership.
RUN mkdir -p /data && chown "$APP_UID":"$APP_UID" /data
WORKDIR /app
COPY --from=build /app ./
USER $APP_UID
EXPOSE 8080
# Probe without curl: HealthProbe exits 0 on HTTP 200 (compose overrides interval/timing).
HEALTHCHECK --interval=10s --timeout=6s --start-period=20s --retries=3 \
    CMD ["dotnet", "SpacePulse.Host.dll", "--healthcheck", "http://localhost:8080/health/ready"]
ENTRYPOINT ["dotnet", "SpacePulse.Host.dll"]
