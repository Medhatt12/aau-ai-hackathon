# SpacePulse backend (`src/backend`)

ASP.NET Core 10 modular monolith (ADR-0003). It has Minimal APIs, EF Core on SQLite (ADR-0004), an MQTTnet 5 ingestion adapter (ADR-0006) and cookie-based demo authentication (ADR-0007).

## Prerequisites

- .NET SDK **10.0.302**, pinned in [`global.json`](global.json) with `rollForward: latestFeature`. That means any 10.0.3xx feature band at or above 302 works.
- Optional: an MQTT broker (Mosquitto, see [`deploy/`](../../deploy/README.md)). Without a broker the API still serves requests, but `/health/ready` reports `mqtt: Unhealthy` (see [Health](#health-and-container-probe)).
- Optional, only to add migrations: `dotnet-ef` 10.x (`dotnet tool install --global dotnet-ef`). The repo has no local tool manifest.

Packages are versioned centrally in [`Directory.Packages.props`](Directory.Packages.props). Restore uses only nuget.org ([`nuget.config`](nuget.config)). Lock files (`packages.lock.json`) are committed (`RestorePackagesWithLockFile`).

## Build and test

Run these from the repository root:

```powershell
dotnet build src/backend
dotnet test  src/backend
```

Test projects (`src/backend/tests`):

| Project | Scope |
|---|---|
| `SpacePulse.Architecture.Tests` | Module boundaries (NetArchTest): only `Contracts` and the module entry point are public, cross-module references only along the allow-list (`Bookings → Rooms.Contracts, Identity.Contracts`; feat-002 design §1), no raw-SQL string APIs (SR-BKG-19), Domain free of EF Core/ASP.NET, BuildingBlocks free of modules, `TimeProvider` used instead of the system clock. |
| `SpacePulse.Modules.DeviceIntegration.Tests` | Ingestion pipeline (validation, identity, dedup and ordering, connection rule) and contract fixtures checked against JSON Schemas. |
| `SpacePulse.Modules.Bookings.Tests` | Booking rules (alignment, current slot, horizon, bookable hours, DST, derived status, check-in window), strict request parsing, slot-claim primary-key violations on a migrated temp-file database (BT-02), backstop mapping, use-case object-level checks, UUIDv4 ids, busy timeout and no sensitive-data logging. |
| `SpacePulse.Api.Tests` | `WebApplicationFactory` integration tests covering auth, CSRF, rate limit, forwarded-header trust, startup validation (secrets/proxy config), session lifecycle (8 h absolute, seed reconciliation, INTEGER timestamps), generic 500 handling, health, rooms, devices, log hygiene and the booking endpoints (R2, R3, B1–B4: validation order and exact problem texts, BR-009 visibility, cancel rules, CSRF, per-user rate limits, 16 KB body limit, route authorization matrix, restart persistence, Data Protection key persistence, US-003-AC5 performance fixture, and the US-005-AC3 concurrency test with 10 test-only users × 20 rounds on a file-based database). They use a temp-file SQLite database, the MQTT adapter is disabled, `BaseAddress = https://localhost` and `AllowedOrigin = https://localhost` (ADR-0007 revision note). Test-host-only hooks: `X-Test-Client-Ip` sets the simulated peer IP, `/__test/throw` throws (never registered in the real host), optional `FakeTimeProvider`. |

Tests need no broker, no network and no secrets. Test passwords are fixed dummy values set inside `SpacePulseApiFactory`.

## Run locally

```powershell
# 1. Supply the demo-user passwords once (stored outside the repo, see "Secrets" below)
dotnet user-secrets set "SpacePulse:DemoUsers:0:Password" "<emma-password>"  --project src/backend/SpacePulse.Host
dotnet user-secrets set "SpacePulse:DemoUsers:1:Password" "<ben-password>"   --project src/backend/SpacePulse.Host
dotnet user-secrets set "SpacePulse:DemoUsers:2:Password" "<felix-password>" --project src/backend/SpacePulse.Host

# 2a. With a local broker on localhost:1883 that requires a password:
dotnet user-secrets set "SpacePulse:Mqtt:Password" "<broker-password>" --project src/backend/SpacePulse.Host
# 2b. ...or without any broker:
$env:SpacePulse__Mqtt__Enabled = "false"

# 3. Run (launch profile "http": http://localhost:5080, ASPNETCORE_ENVIRONMENT=Development)
dotnet run --project src/backend/SpacePulse.Host
```

When the app starts it creates and migrates the SQLite database and seeds users, rooms and devices before it accepts traffic (see [Persistence](#persistence-and-migrations)).

The default connection string `Data Source=spacepulse.db` is relative. The file is therefore created in the **working directory of the process**. Set `ConnectionStrings__SpacePulse` to an absolute path if you want a fixed location. `*.db`, `*.db-wal` and `*.db-shm` are git-ignored.

### Quick check (PowerShell)

```powershell
Invoke-RestMethod http://localhost:5080/health/live
# Login: Content-Type application/json and an Origin equal to AllowedOrigin are mandatory (CSRF guard)
$s = New-Object Microsoft.PowerShell.Commands.WebRequestSession
Invoke-RestMethod http://localhost:5080/api/v1/auth/login -Method Post -WebSession $s `
  -ContentType 'application/json' -Headers @{ Origin = 'http://localhost:4200' } `
  -Body '{"email":"emma@spacepulse.local","password":"<emma-password>"}'
```

The session cookie `__Host-spacepulse` is always `Secure` (ADR-0007 revision note). Browsers accept it on `http://localhost`. Non-browser clients such as `Invoke-RestMethod`/`curl` may not send it back over plain HTTP. For manual API checks over HTTP, enable `InsecureDevCookie` (Development only, see below).

## Configuration

Configuration sources follow the ASP.NET Core defaults, in increasing priority: `appsettings.json` → `appsettings.{Environment}.json` → user secrets (Development only) → environment variables → command line. In an environment variable name, every `:` becomes `__` (double underscore).

| Key | Environment variable | Default (`appsettings.json`) | Notes |
|---|---|---|---|
| `ConnectionStrings:SpacePulse` | `ConnectionStrings__SpacePulse` | `Data Source=spacepulse.db` | One SQLite file shared by all modules. Busy timeout is forced to ≥ 5 s and WAL is enabled at startup. The container image sets `Data Source=/data/spacepulse.db`. |
| `SpacePulse:Security:AllowedOrigin` | `SpacePulse__Security__AllowedOrigin` | `""` (Development: `http://localhost:4200`) | **Required.** Must be an absolute `http(s)` origin with no path and no trailing slash. It is compared exactly with the `Origin` header on POST/PUT/PATCH/DELETE. Startup fails if it is missing or invalid. Stack default is `http://localhost:8080`. |
| `SpacePulse:Security:InsecureDevCookie` | `SpacePulse__Security__InsecureDevCookie` | `false` | `true` changes the cookie name to `spacepulse` and turns `Secure` off. Startup **fails** unless `ASPNETCORE_ENVIRONMENT=Development`. |
| `SpacePulse:Security:TrustForwardedHeaders` | `SpacePulse__Security__TrustForwardedHeaders` | `false` | Honors `X-Forwarded-For` (`ForwardLimit = 1`) so the login rate limit partitions by real client IP behind nginx. The header is used **only** when the direct peer is loopback or inside `KnownProxyNetworks`; from any other peer it is ignored. Startup fails when this is `true` and `KnownProxyNetworks` is empty. Compose: `true`. |
| `SpacePulse:Security:KnownProxyNetworks:{i}` | `SpacePulse__Security__KnownProxyNetworks__{i}` | *(empty)* | CIDR networks of trusted reverse proxies, e.g. `SpacePulse__Security__KnownProxyNetworks__0=10.89.10.0/24` (compose network). **Required** (≥ 1 entry) when `TrustForwardedHeaders=true`; each entry must be valid CIDR. The default loopback trust is kept. |
| `SpacePulse:Security:LoginPermitsPerMinute` | `SpacePulse__Security__LoginPermitsPerMinute` | `5` | Fixed 1-minute window per client IP. Valid range is 1–1000. A rejected request gets 429 `auth.rate-limited` with `Retry-After`. |
| `SpacePulse:Timers:StaleThresholdSeconds` | `SpacePulse__Timers__StaleThresholdSeconds` | `30` | Range 1–3600. Sets when a device becomes `Offline` because no valid message arrived. |
| `SpacePulse:Timers:CheckInLeadSeconds` / `GracePeriodSeconds` | `SpacePulse__Timers__CheckInLeadSeconds` / `…GracePeriodSeconds` | `600` / `600` | Range 1–3600. Used for a booking's `checkInWindow`. |
| `SpacePulse:Organization:TimeZone` | `SpacePulse__Organization__TimeZone` | `Europe/Vienna` | IANA id for BR-005 (horizon by local date, bookable hours). Startup fails if the runtime cannot resolve it (missing tz data). On Windows hosts (no ICU because of `InvariantGlobalization`) `Europe/Vienna` falls back to `W. Europe Standard Time`. |
| `SpacePulse:Bookings:BookableFrom` / `BookableTo` | `SpacePulse__Bookings__BookableFrom` / `…BookableTo` | `07:00` / `22:00` | Local `HH:mm`, on 15-minute boundaries, From < To. |
| `SpacePulse:Security:UserWritePermitsPerMinute` / `UserReadPermitsPerMinute` | `SpacePulse__Security__UserWritePermitsPerMinute` / `…UserReadPermitsPerMinute` | `20` / `120` | Per-user fixed 1-minute windows (SR-BKG-11): B1 + B4 share the write budget; R2, R3, B2, B3 use the read budget. 429 `request.rate-limited` with `Retry-After`. |
| `SpacePulse:Security:MaxApiRequestBodyBytes` | `SpacePulse__Security__MaxApiRequestBodyBytes` | `16384` | Body limit for `/api/*` (SR-BKG-12); larger bodies get 413 `request.too-large`. |
| `SpacePulse:DataProtection:KeysPath` | `SpacePulse__DataProtection__KeysPath` | `""` | Empty = framework default. When set, Data Protection keys are persisted there (directory created), so session cookies survive host re-creation (ADR-0007 revision 2026-11-28, OBS-05). The image sets `/data/dp-keys`. |
| `SpacePulse:Mqtt:Enabled` | `SpacePulse__Mqtt__Enabled` | `true` | `false` disables the adapter. `/health/ready` then stays 503. |
| `SpacePulse:Mqtt:Host` | `SpacePulse__Mqtt__Host` | `localhost` | Required. Use `broker` inside compose. |
| `SpacePulse:Mqtt:Port` | `SpacePulse__Mqtt__Port` | `1883` | Range 1–65535. |
| `SpacePulse:Mqtt:Username` | `SpacePulse__Mqtt__Username` | `spacepulse-backend` | Credentials are sent only when this is non-empty. |
| `SpacePulse:Mqtt:Password` | `SpacePulse__Mqtt__Password` | `""` | **Secret.** Supply via env/user secrets. When `Enabled=true` and `Username` is non-empty, startup fails if it is shorter than 12 characters or a known placeholder (see below). |
| `SpacePulse:Mqtt:ClientId` | `SpacePulse__Mqtt__ClientId` | `spacepulse-backend` | Required. The session is persistent (clean session = false), so keep the ID stable. |
| `SpacePulse:DemoUsers:{i}:Email` | `SpacePulse__DemoUsers__{i}__Email` | `emma@` / `ben@` / `felix@spacepulse.local` (i = 0, 1, 2) | Must be unique (case-insensitive). |
| `SpacePulse:DemoUsers:{i}:DisplayName` | `SpacePulse__DemoUsers__{i}__DisplayName` | `Emma` / `Ben` / `Felix` | Required. |
| `SpacePulse:DemoUsers:{i}:Role` | `SpacePulse__DemoUsers__{i}__Role` | `Employee` / `Employee` / `FacilityManager` | Must be `Employee` or `FacilityManager`. |
| `SpacePulse:DemoUsers:{i}:Password` | `SpacePulse__DemoUsers__{i}__Password` | `""` | **Secret, required.** Startup fails while any configured user has no password, a password shorter than 12 characters, or a known placeholder (see below). The error message names only the config key, never the user or value. |
| `ASPNETCORE_ENVIRONMENT` | same | `Production` (launch profile: `Development`) | Development enables user secrets, `appsettings.Development.json` and `InsecureDevCookie`. |
| `ASPNETCORE_HTTP_PORTS` / `ASPNETCORE_URLS` | same | launch profile `http://localhost:5080`. Image: `8080` | Standard Kestrel binding. |

Options are validated at startup (`ValidateOnStart`). If any value is invalid, the host stops with an `OptionsValidationException` that lists the offending **keys**.

**Secret policy (SEC-01, `SecretPolicy` in BuildingBlocks):** demo-user passwords and the MQTT backend password must be ≥ 12 characters and must not be a placeholder from a hard-coded deny-list (case-insensitive, e.g. `changeme`, `CHANGE_ME`, `password`, `<set-me>`, `example`, `secret`). `deploy/scripts/new-env.*` generates 32-character values.

The user seed reconciles the users with configuration on every start (keyed by e-mail, in one transaction). Display name and role are overwritten, and the password hash is refreshed if the configured password changed. If a configured user's password or role changed, **all of that user's sessions are revoked**. Users removed from the configuration are **deleted** together with their sessions (SEC-04).

**Sessions (SEC-05):** a server-side session has an absolute lifetime of 8 h from `CreatedAtUtc` (via `TimeProvider`), independent of the sliding cookie renewal. Older sessions are rejected and deleted on validation, and all expired sessions are purged at startup. A successful login that arrives with a valid session cookie revokes that previous session.

### Secrets: how passwords are supplied

No secret is committed. `appsettings.json` contains only empty `Password` values.

- **Local development:** use `dotnet user-secrets` (`UserSecretsId` = `spacepulse-backend-dev`, stored in your user profile, outside the repo) or process environment variables.
- **Containers/compose:** use environment variables taken from the git-ignored `.env`. `.env.example` holds placeholders only. Create `.env` with `deploy/scripts/new-env.ps1` / `new-env.sh`, which fills every empty `*_PASSWORD` variable with a random value. The compose `backend` service (active in `deploy/compose.yaml`) maps these variables to `SpacePulse__DemoUsers__{0,1,2}__Password` and `SpacePulse__Mqtt__Password`.
- Passwords are stored only as `PasswordHasher<T>` hashes in `identity_users`. Logs contain user GUIDs only, never e-mails, names, passwords or cookies (BR-032).

## Endpoints (rest-api-v1, ITER-01 subset)

| ID | Route | Auth |
|---|---|---|
| A1 | `POST /api/v1/auth/login` `{email,password}` → 200 `Me` + cookie | anonymous, rate-limited |
| A2 | `POST /api/v1/auth/logout` `{}` → 204 (deletes the server-side session) | signed in |
| A3 | `GET /api/v1/auth/me` → `Me` | signed in |
| R1 | `GET /api/v1/rooms` → `Room[]` (7 seeded rooms) | signed in |
| D1 | `GET /api/v1/devices` → `Device[]` (sorted by `roomId`, `deviceId`) | FacilityManager |
| R2 | `GET /api/v1/rooms/availability?startUtc=&endUtc=&attendees=` → free `Room[]` | signed in (read budget) |
| R3 | `GET /api/v1/rooms/{roomId}/schedule?fromUtc=&toUtc=` (≤ 7 d) → `ScheduleItem[]` (BR-009 visibility) | signed in (read budget) |
| B1 | `POST /api/v1/bookings` `{roomId,startUtc,endUtc,attendees,title?}` → 201 `Booking` | signed in (write budget) |
| B2 | `GET /api/v1/bookings/mine?fromUtc=&toUtc=` (defaults now − 7 d / now + 15 d, ≤ 31 d) → own `Booking[]` | signed in (read budget) |
| B3 | `GET /api/v1/bookings/{id}` → `Booking` (Employee non-owner → 404) | owner / FacilityManager |
| B4 | `POST /api/v1/bookings/{id}/cancel` `{reason?}` → `Booking` (FM on others: reason required) | owner / FacilityManager (write budget) |
| — | `GET /health/live`, `GET /health/ready` | anonymous |

Booking times in requests must be UTC strings ending in `Z` (`yyyy-MM-ddTHH:mm:ss[.fff]Z`) and on 15-minute boundaries; validation order and the exact `detail` texts follow [feat-002-booking-design §4](../../docs/architecture/feat-002-booking-design.md). Every other route requires a session (fallback policy). Errors are RFC 9457 ProblemDetails with `code` and `traceId`. Every POST/PUT/PATCH/DELETE must send `Content-Type: application/json` (otherwise 415 `request.json-required`) and `Origin` equal to `AllowedOrigin` (otherwise 403 `request.origin-invalid`). No CORS policy is registered.

## Health and container probe

- `GET /health/live` → `200 text/plain Healthy`. No checks run.
- `GET /health/ready` → `{"status":"Healthy|Unhealthy","checks":{"sqlite":"…","mqtt":"…"}}` with 200 or 503:
  - `sqlite` opens the existing database file without creating it and runs `SELECT 1`.
  - `mqtt` requires the client to be connected **and** its subscriptions acknowledged.
- **Probe mode for containers:** `dotnet SpacePulse.Host.dll --healthcheck [url]`. The default URL is `http://localhost:8080/health/ready`. The probe sends one GET with a 5 s timeout and exits with `0` on a 2xx response, otherwise `1`. It does **not** start the web host. The `aspnet` runtime image ships without `curl`, so [`deploy/backend.Containerfile`](../../deploy/backend.Containerfile) uses this mode in its `HEALTHCHECK`.

  Locally you can run `dotnet run --project src/backend/SpacePulse.Host -- --healthcheck http://localhost:5080/health/ready`.

## MQTT ingestion

`MqttAdapterService` is a `BackgroundService` built on MQTTnet 5. It uses MQTT 3.1.1 with a persistent session, keep-alive 10 s and connect timeout 10 s. It reconnects with its own exponential backoff (1 s … 30 s) and supervises the connection every 2 s. It subscribes with QoS 1 to `spacepulse/v1/aau/devices/+/status` and `spacepulse/v1/aau/devices/+/telemetry` (never `#`).

Each message passes `DeviceIngestionPipeline`, which checks:
- size limit, topic, and JSON Schema (`mqtt:status@v1` / `mqtt:telemetry@v1`);
- identity (topic and payload `deviceId` match, the device is registered and active, room and evidence class match the registry);
- duplicate `messageId`, sequence/boot ordering.

Rejections are logged with a reason code and the device ID, never with the payload. Device state is held in memory: `lastSeenUtc` is the backend receipt time from `TimeProvider`.

Test coverage note (CR-06): the adapter's connection-state transitions (connect → subscribed → `IsConnectedAndSubscribed=true`, disconnect/backoff → `false`) are **not** unit-tested; they are covered by the compose smoke (`/health/ready` with a real broker). API tests use a fake `IMqttConnectionState`.

## Schema-file linking

The JSON Schemas have one source: `docs/architecture/contracts/schemas/`. `Directory.Build.props` defines `SpacePulseContractsDir`. `SpacePulse.Modules.DeviceIntegration.csproj` **links** `mqtt-status-v1.schema.json` and `mqtt-telemetry-v1.schema.json` from there and copies them to `contracts/schemas/` in the build/publish output. The files are never hand-copied.

`ContractSchemas.EnsureLoaded()` runs during service registration, so startup fails fast if a schema is missing. The DeviceIntegration test project links the contract fixtures (`docs/architecture/contracts/fixtures`) the same way. A container build must therefore include `docs/architecture/contracts` in its build context.

## Persistence and migrations

- **One SQLite file, one `DbContext` per module.** Each module has its own table prefix and its own migrations history table:

  | Module | DbContext | Tables | History table |
  |---|---|---|---|
  | Identity | `IdentityDbContext` | `identity_users`, `identity_sessions` | `__identity_migrations` |
  | Rooms | `RoomsDbContext` | `room_rooms` | `__room_migrations` |
  | DeviceIntegration | `DeviceIntegrationDbContext` | `device_devices` | `__device_migrations` |
  | Bookings | `BookingsDbContext` | `booking_bookings`, `booking_room_slot_claims`, `booking_user_slot_claims` | `__booking_migrations` |

- **EF Core migrations** live in each module's `Infrastructure/Migrations` (`Initial*`, 2026-11-27). Do not use `EnsureCreated`.
- **Timestamps (ADR-0004, CR-03):** every `DateTimeOffset` property is stored as UTC unix milliseconds in an `INTEGER` column via the shared `UnixMillisecondsDateTimeOffsetConverter` (`ConfigureConventions` → `UseUnixMillisecondsTimestamps()` in every module DbContext). Values read back with offset 0 and millisecond precision.
- **Applied at startup.** `ModuleInitializationService` is the first hosted service, so it runs before the MQTT adapter starts. It sets `PRAGMA journal_mode=WAL`, then runs each module's `IModuleInitializer` in order: Identity (10) → Rooms (20) → DeviceIntegration (30) → Bookings (50; 40 is reserved for Occupancy). Each initializer calls `Database.MigrateAsync()` and then an idempotent seed:
  - users: purge expired sessions, then reconcile with config (upsert; delete unconfigured users; revoke sessions on password/role change);
  - rooms: upsert of name, capacity and equipment from [seed-data.md](../../docs/architecture/seed-data.md);
  - devices: insert missing registry rows only. Existing device rows are never overwritten, because they may be re-assigned or deactivated later.
- Adding a migration (generate, review, commit; it is applied on the next start):

  ```powershell
  dotnet ef migrations add <Name> `
    --project src/backend/Modules/SpacePulse.Modules.Rooms `
    --startup-project src/backend/SpacePulse.Host `
    --context RoomsDbContext --output-dir Infrastructure/Migrations
  ```

  `Microsoft.EntityFrameworkCore.Design` is referenced (private) by the Host. Each module also has an `IDesignTimeDbContextFactory` (default connection string). The Identity initial migration was regenerated on 2026-11-28 for CR-03 (`identity_sessions.CreatedAtUtc` is `INTEGER`). Its new ID is `20261127233553_InitialIdentity`. It was generated with dotnet-ef 9.0.9 against runtime 10.0.15 (the tool warns about the version but the output is correct).
- **One-time reset after the Identity regeneration (CR-10):** if you created a database before 2026-11-28, delete it once: the local `spacepulse.db*` files, or the compose volume `spacepulse_backend-data` (`podman volume rm spacepulse_backend-data` while the stack is down). An old database has a history row for the previous migration ID and an incompatible `identity_sessions` schema.
- **Booking integrity (ADR-0004 + amendment):** one row per 15-minute slot in `booking_room_slot_claims` (PK `RoomId, SlotStartUtc`) and `booking_user_slot_claims` (PK `UserId, SlotStartUtc`). Create and cancel run in a `BEGIN IMMEDIATE` transaction (`SqliteConnection.BeginTransaction(deferred: false)`); conflict, overlap and the 5-booking limit are checked under the write lock, and a PK violation is mapped to 409 as a backstop (never 500). Bookings connections set `PRAGMA busy_timeout=5000` (connection interceptor) so waiting writers use SQLite's fine-grained busy handler; this cut the US-005-AC3 test from ~27 s to ~6 s. `InitialBookings` (2026-11-28) was generated with dotnet-ef 9.0.9.
- **Never regenerate a committed migration again.** From now on, schema changes always get a new migration (`dotnet ef migrations add <Name>`); committed migrations are not edited, removed or re-created.
- Resetting the local database means deleting the local `spacepulse.db*` files yourself. Never do this to a shared or demo volume without agreement.

## Module layout

```
src/backend/
├─ global.json, Directory.Build.props, Directory.Packages.props, nuget.config, SpacePulse.slnx
├─ SpacePulse.Host/                 composition root: Program.cs, security (cookie, policies, CSRF middleware,
│                                   rate limiter, forwarded headers), health checks + --healthcheck probe,
│                                   ModuleInitializationService, UTC JSON converter, ProblemDetails setup
├─ SpacePulse.BuildingBlocks/       shared kernel: ApiProblem/ProblemCodes, roles/policies/claims, SQLite helpers,
│                                   IModuleInitializer + ModuleOrder, Organization.DefaultId (DEC-003 seam)
├─ Modules/
│  ├─ SpacePulse.Modules.Identity/          users, sessions, login/logout/me (A1–A3), demo-user seed
│  ├─ SpacePulse.Modules.Rooms/             room catalog + seed, R1
│  ├─ SpacePulse.Modules.DeviceIntegration/ device registry + seed, MQTT adapter, ingestion pipeline, D1
│  └─ SpacePulse.Modules.Bookings/          bookings + slot claims, R2, R3, B1–B4 (uses Rooms/Identity Contracts only)
│     (each module: <Module>Module.cs entry point, Contracts/ (public), Application/, Domain/, Infrastructure/,
│      plus Endpoints/ | Ingestion/ | Jobs/ as needed — everything except Contracts and the entry point is internal)
└─ tests/
   ├─ SpacePulse.Architecture.Tests/
   ├─ SpacePulse.Modules.DeviceIntegration.Tests/
   ├─ SpacePulse.Modules.Bookings.Tests/
   └─ SpacePulse.Api.Tests/
```

## Logging

The app logs only to the console (simple console, single line, UTC timestamps, no colors). It writes no log files or log tables (US-001-AC6a). Defaults: `Microsoft.AspNetCore` and `Microsoft.EntityFrameworkCore` at `Warning`, everything else at `Information`. Override with `Logging__LogLevel__<Category>`.
