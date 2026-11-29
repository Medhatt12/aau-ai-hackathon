using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Energy.Domain;
using SpacePulse.Modules.Energy.Infrastructure;
using SpacePulse.Modules.Energy.Jobs;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Rooms.Contracts;
using Xunit;

namespace SpacePulse.Modules.Energy.Tests;

/// <summary>
/// Engine under test: real <see cref="EnergyEngine"/> + migrated temp-file SQLite (never in-memory), fake clock and fakes
/// for every other module contract. <see cref="RunAsync"/> = one engine wake-up (design §4.1).
/// </summary>
internal sealed class EngineHarness : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

    private readonly string path = Path.Combine(Path.GetTempPath(), $"spacepulse-energy-{Guid.NewGuid():N}.db");
    private ServiceProvider services = null!;

    private EngineHarness(EnergyTimerOptions timers)
    {
        Timers = timers;
    }

    public FakeTimeProvider Time { get; } = new(Start);

    public EnergyTimerOptions Timers { get; }

    public FakeDevices Devices { get; } = new();

    public FakeOccupancy Occupancy { get; } = new();

    public FakeBoard Board { get; } = new();

    public RecordingPublisher Publisher { get; } = new();

    public RecordingEvents Events { get; } = new();

    public ListLoggerProvider Logs { get; } = new();

    /// <summary>Fails the next <see cref="FailingSaveInterceptor.FailNext"/> <c>SaveChanges</c> calls of the engine's context.</summary>
    public FailingSaveInterceptor Saves { get; } = new();

    public EnergyEngine Engine { get; private set; } = null!;

    public RoomEnergySnapshots Snapshots { get; private set; } = null!;

    public EnergyInputQueue Queue { get; private set; } = null!;

    public string ConnectionString => $"Data Source={path};Default Timeout=5";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Demo timers by default (D = 60 s, M = 60 s, L = 900 s); rooms orion + vega with Online devices.</summary>
    public static async Task<EngineHarness> CreateAsync(EnergyTimerOptions? timers = null, params string[] rooms)
    {
        var harness = new EngineHarness(timers ?? new EnergyTimerOptions { EcoVacantDelaySeconds = 60, EcoMinIntervalSeconds = 60, EcoLookaheadSeconds = 900 });
        foreach (var room in rooms.Length == 0 ? ["orion", "vega"] : rooms)
        {
            harness.Devices.Add(room);
        }

        harness.BuildServices();
        await using (var scope = harness.services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<EnergyDbContext>().Database.MigrateAsync(Ct);
        }

        harness.StartEngine();
        return harness;
    }

    /// <summary>Simulates a backend restart: new engine, queue and snapshot on the same database (memory lost).</summary>
    public void Restart() => StartEngine();

    public Task RunAsync() => Engine.RunOnceAsync(Ct);

    public async Task AdvanceAndRunAsync(double seconds)
    {
        Time.Advance(TimeSpan.FromTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond)));
        await RunAsync();
    }

    /// <summary>Sets the occupancy store and enqueues the integration event input (as the Occupancy handler would).</summary>
    public void SetOccupancy(string roomId, OccupancyState state, bool raiseEvent = true)
    {
        Occupancy.Set(roomId, state);
        if (raiseEvent)
        {
            Queue.Enqueue(new OccupancyInput(roomId, state));
        }
    }

    public void SetAllOccupancy(OccupancyState state)
    {
        foreach (var device in Devices.List())
        {
            SetOccupancy(device.RoomId, state);
        }
    }

    public IndicatorAckReceived Ack(IndicatorCommand command, IndicatorAckResult result, string? mode = null, string? deviceId = null, bool duplicate = false) =>
        AckFor(command.CommandId, command.RoomId, deviceId ?? command.DeviceId, result, mode ?? (command.Mode == IndicatorMode.Eco ? "eco" : "comfort"), duplicate);

    public IndicatorAckReceived AckFor(Guid commandId, string roomId, string deviceId, IndicatorAckResult result, string? mode, bool duplicate = false)
    {
        var reason = result is IndicatorAckResult.Rejected or IndicatorAckResult.Failed or IndicatorAckResult.Expired ? "invalid_command" : null;
        var ack = new IndicatorAckReceived(deviceId, roomId, commandId, 1, result, reason, mode, duplicate, Time.GetUtcNow());
        Queue.Enqueue(new AckInput(ack));
        return ack;
    }

    public async Task<List<ModeCommand>> RowsAsync(string? roomId = null)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergyDbContext>();
        var rows = await db.ModeCommands.AsNoTracking().Where(c => roomId == null || c.RoomId == roomId).ToListAsync(Ct);
        return rows.OrderBy(c => c.DecidedAtUtc).ToList();
    }

    public async Task InsertAsync(params ModeCommand[] rows)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EnergyDbContext>();
        db.ModeCommands.AddRange(rows);
        await db.SaveChangesAsync(Ct);
    }

    public RoomEnergyDto? Energy(string roomId) => Snapshots.Get(roomId);

    public SustainabilityQuery CreateQuery(EnergyOptions? options = null, FakeReleases? releases = null)
    {
        var scope = services.CreateScope(); // disposed with the provider
        OrganizationTimeZone.TryResolve("Europe/Vienna", out var zone);
        return new SustainabilityQuery(
            scope.ServiceProvider.GetRequiredService<EnergyDbContext>(),
            Devices,
            new FakeRooms(),
            releases ?? new FakeReleases(),
            Snapshots,
            new EcoTimersQuery(Options.Create(Timers)),
            Options.Create(options ?? new EnergyOptions()),
            new OrganizationTimeZone("Europe/Vienna", zone),
            Time);
    }

    public async ValueTask DisposeAsync()
    {
        await services.DisposeAsync();
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(path + suffix);
            }
            catch (IOException)
            {
                // best effort temp cleanup
            }
        }
    }

    private void BuildServices()
    {
        var collection = new ServiceCollection();
        collection.AddDbContext<EnergyDbContext>(o => o.UseModuleSqlite(ConnectionString, EnergyDbContext.MigrationsHistoryTable).AddInterceptors(Saves));
        collection.AddScoped<IBookingBoardQueries>(_ => Board);
        services = collection.BuildServiceProvider();
    }

    private void StartEngine()
    {
        Snapshots = new RoomEnergySnapshots();
        Queue = new EnergyInputQueue(Time, new LoggerFactory([Logs]).CreateLogger<EnergyInputQueue>());
        Engine = new EnergyEngine(
            services.GetRequiredService<IServiceScopeFactory>(),
            Queue,
            Devices,
            Publisher,
            Occupancy,
            Snapshots,
            Events,
            Options.Create(Timers),
            Options.Create(new EnergyOptions()),
            Time,
            new LoggerFactory([Logs]).CreateLogger<EnergyEngine>());
    }
}

internal sealed class FailingSaveInterceptor : SaveChangesInterceptor
{
    private int failNext;

    /// <summary>Number of upcoming <c>SaveChanges</c> calls that throw (simulated SQLite failure) before anything is written.</summary>
    public int FailNext
    {
        get => Volatile.Read(ref failNext);
        set => Volatile.Write(ref failNext, value);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ThrowIfArmed();
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        ThrowIfArmed();
        return ValueTask.FromResult(result);
    }

    private void ThrowIfArmed()
    {
        if (Interlocked.Decrement(ref failNext) >= 0)
        {
            throw new DbUpdateException("simulated SQLite failure (test)");
        }

        Interlocked.Exchange(ref failNext, 0);
    }
}

internal sealed class FakeDevices : IIndicatorDevices
{
    private readonly ConcurrentDictionary<string, IndicatorDeviceDto> devices = new(StringComparer.Ordinal);

    public void Add(string roomId, string connection = DeviceConnection.Online, string evidenceClass = "SIMULATED") =>
        devices[roomId] = new IndicatorDeviceDto(roomId, $"sim-{roomId}-01", evidenceClass, connection, null, null);

    public void SetConnection(string roomId, string connection) => devices[roomId] = devices[roomId] with { Connection = connection };

    public void Report(string roomId, string mode, DateTimeOffset at) => devices[roomId] = devices[roomId] with { ReportedIndicatorMode = mode, ReportedAtUtc = at };

    public IReadOnlyList<IndicatorDeviceDto> List() => devices.Values.OrderBy(d => d.RoomId, StringComparer.Ordinal).ToList();

    public IndicatorDeviceDto? FindByRoom(string roomId) => devices.GetValueOrDefault(roomId);
}

internal sealed class FakeOccupancy : IOccupancyQueries
{
    private readonly ConcurrentDictionary<string, OccupancyState> states = new(StringComparer.Ordinal);

    public void Set(string roomId, OccupancyState state) => states[roomId] = state;

    public RoomOccupancyDto GetCurrent(string roomId)
    {
        var state = states.GetValueOrDefault(roomId, OccupancyState.Unknown);
        return new RoomOccupancyDto(roomId, state, state == OccupancyState.Unknown ? UnknownReason.Stale : null, "SIMULATED", null, null);
    }

    public RoomNoiseDto GetNoise(string roomId) => new(roomId, NoiseLevel.Unknown, null, null, null);
}

internal sealed class FakeBoard : IBookingBoardQueries
{
    private readonly ConcurrentDictionary<string, RoomBookingNowDto> rooms = new(StringComparer.Ordinal);

    public void Booked(string roomId, DateTimeOffset until, bool unconfirmed = false) =>
        rooms[roomId] = new RoomBookingNowDto(roomId, BoardBookingNow.Booked, until, null, unconfirmed);

    public void Next(string roomId, DateTimeOffset start) => rooms[roomId] = new RoomBookingNowDto(roomId, BoardBookingNow.Free, null, start, false);

    public void Clear(string roomId) => rooms.TryRemove(roomId, out _);

    public Task<IReadOnlyDictionary<string, RoomBookingNowDto>> GetNowAsync(DateTimeOffset now, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, RoomBookingNowDto>>(new Dictionary<string, RoomBookingNowDto>(rooms, StringComparer.Ordinal));
}

internal sealed class RecordingPublisher : IIndicatorCommandPublisher
{
    private readonly ConcurrentQueue<IndicatorCommand> commands = new();

    public IndicatorPublishOutcome Outcome { get; set; } = IndicatorPublishOutcome.Published;

    /// <summary>Real (wall-clock) time each publish waits before completing, e.g. a slow broker PUBACK (honours cancellation).</summary>
    public TimeSpan Latency { get; set; }

    /// <summary>The publish never completes on its own: it ends only when its token is cancelled (hung broker).</summary>
    public bool Hang { get; set; }

    /// <summary>Peak number of publishes in flight at the same time.</summary>
    public int MaxConcurrent => maxConcurrent;

    private int inFlight;
    private int maxConcurrent;

    public IReadOnlyList<IndicatorCommand> Commands => commands.ToArray();

    public IReadOnlyList<IndicatorCommand> For(string roomId) => Commands.Where(c => c.RoomId == roomId).ToList();

    public IndicatorCommand Last(string roomId) => For(roomId)[^1];

    public async Task<IndicatorPublishOutcome> PublishAsync(IndicatorCommand command, CancellationToken ct)
    {
        commands.Enqueue(command);
        if (!Hang && Latency == TimeSpan.Zero)
        {
            return Outcome;
        }

        var now = Interlocked.Increment(ref inFlight);
        InterlockedMax(ref maxConcurrent, now);
        try
        {
            await Task.Delay(Hang ? Timeout.InfiniteTimeSpan : Latency, ct);
            return Outcome;
        }
        finally
        {
            Interlocked.Decrement(ref inFlight);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }
}

internal sealed class RecordingEvents : IIntegrationEventPublisher
{
    private readonly ConcurrentQueue<object> events = new();

    public IReadOnlyList<object> All => events.ToArray();

    public IReadOnlyList<string> ModeChanges => events.OfType<RoomModeChanged>().Select(e => e.RoomId).ToList();

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : class
    {
        events.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class FakeRooms : IRoomQueries
{
    private static readonly RoomDto[] Rooms =
    [
        new("atlas", "Atlas", 20, []),
        new("cygnus", "Cygnus", 4, []),
        new("lyra", "Lyra", 12, []),
        new("nova", "Nova", 6, []),
        new("orion", "Orion", 6, []),
        new("polaris", "Polaris", 8, []),
        new("vega", "Vega", 4, []),
    ];

    public Task<IReadOnlyList<RoomDto>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RoomDto>>(Rooms);

    public Task<RoomDto?> FindAsync(string roomId, CancellationToken cancellationToken) => Task.FromResult(Rooms.FirstOrDefault(r => r.RoomId == roomId));
}

internal sealed class FakeReleases : IBookingReleaseQueries
{
    public List<ReleasedBookingDto> Released { get; } = [];

    public (DateTimeOffset From, DateTimeOffset To)? LastWindow { get; private set; }

    public Task<IReadOnlyList<ReleasedBookingDto>> GetReleasedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        LastWindow = (fromUtc, toUtc);
        return Task.FromResult<IReadOnlyList<ReleasedBookingDto>>(Released.Where(r => r.ReleasedAtUtc >= fromUtc && r.ReleasedAtUtc < toUtc).ToList());
    }
}

internal sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    public IReadOnlyList<string> Entries => entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new ListLogger(entries);

    public void Dispose()
    {
    }

    private sealed class ListLogger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue(formatter(state, exception));
    }
}

/// <summary>Europe/Vienna wall-clock → UTC.</summary>
internal static class Vienna
{
    private static readonly TimeZoneInfo Zone = OrganizationTimeZone.TryResolve("Europe/Vienna", out var zone) ? zone : throw new InvalidOperationException("Europe/Vienna not available");

    public static DateTimeOffset Local(int year, int month, int day, int hour, int minute = 0, int second = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified), Zone), TimeSpan.Zero);
}
