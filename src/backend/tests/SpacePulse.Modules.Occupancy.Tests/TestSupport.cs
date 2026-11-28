using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Occupancy.Application;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using SpacePulse.Modules.Occupancy.Infrastructure;
using SpacePulse.Modules.Occupancy.Jobs;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary>
/// The Occupancy module as the host wires it (<see cref="OccupancyModule.AddOccupancyModule"/>) on a migrated, file-based
/// temp SQLite database (never in-memory), a <see cref="FakeTimeProvider"/>, recorded events and captured logs.
/// Sensors = the six seeded simulated devices (Atlas has none, seed-data.md).
/// </summary>
internal sealed class OccupancyTestHost : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 50, 0, TimeSpan.Zero);

    public static readonly IReadOnlyList<RoomSensor> SeedSensors =
        new[] { "orion", "vega", "lyra", "nova", "polaris", "cygnus" }.Select(r => new RoomSensor(r, $"sim-{r}-01", "SIMULATED")).ToList();

    private readonly ServiceProvider provider;
    private readonly List<AsyncServiceScope> scopes = [];
    private bool keepDatabase;

    private OccupancyTestHost(string path, FakeTimeProvider time, IReadOnlyDictionary<string, string?> settings)
    {
        DatabasePath = path;
        Time = time;
        var values = new Dictionary<string, string?>(settings) { ["ConnectionStrings:SpacePulse"] = $"Data Source={path}" };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(Logs).SetMinimumLevel(LogLevel.Debug));
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton(Events);
        services.AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, RecordingHandler>();
        services.AddScoped<IIntegrationEventHandler<RoomNoiseUpdated>, NoiseRecordingHandler>();
        services.AddOccupancyModule(configuration);
        provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public string DatabasePath { get; }

    public FakeTimeProvider Time { get; }

    public RecordedEvents Events { get; } = new();

    public CapturedLogs Logs { get; } = new();

    public IServiceProvider Services => provider;

    public IOccupancyIngestion Ingestion => provider.GetRequiredService<IOccupancyIngestion>();

    public IOccupancyQueries Queries => provider.GetRequiredService<IOccupancyQueries>();

    public IIngestionStatus Status => provider.GetRequiredService<IIngestionStatus>();

    public OccupancyStaleSweeper Sweeper => provider.GetServices<IHostedService>().OfType<OccupancyStaleSweeper>().Single();

    /// <summary>Builds the host, runs the module initializer (migrations) and configures the seeded sensors.</summary>
    public static async Task<OccupancyTestHost> CreateAsync(
        string? databasePath = null,
        DateTimeOffset? now = null,
        IReadOnlyDictionary<string, string?>? settings = null,
        bool configureSensors = true,
        bool keepDatabase = false)
    {
        var host = new OccupancyTestHost(
            databasePath ?? Path.Combine(Path.GetTempPath(), $"spacepulse-occupancy-{Guid.NewGuid():N}.db"),
            new FakeTimeProvider(now ?? Start),
            settings ?? new Dictionary<string, string?>());
        host.keepDatabase = keepDatabase;
        await using (var scope = host.provider.CreateAsyncScope())
        {
            foreach (var initializer in scope.ServiceProvider.GetServices<IModuleInitializer>())
            {
                await initializer.InitializeAsync(TestContext.Current.CancellationToken);
            }
        }

        if (configureSensors)
        {
            host.Ingestion.ConfigureSensors(SeedSensors);
        }

        return host;
    }

    /// <summary>A scoped <see cref="IOccupancyHistory"/> (scope disposed with the host).</summary>
    public IOccupancyHistory History()
    {
        var scope = provider.CreateAsyncScope();
        scopes.Add(scope);
        return scope.ServiceProvider.GetRequiredService<IOccupancyHistory>();
    }

    /// <summary>Observation of the room's seeded sensor received "now" (fresh, synced clock).</summary>
    public OccupancyObservation Observation(string roomId, OccupancyState state, DateTimeOffset? eventAt = null, DateTimeOffset? receivedAt = null, Guid? bootId = null, bool late = false, bool clockSkew = false, DateTimeOffset? deviceTime = null)
    {
        var received = receivedAt ?? Time.GetUtcNow();
        var at = eventAt ?? received;
        return new OccupancyObservation($"sim-{roomId}-01", roomId, bootId ?? Boot, state, at, deviceTime ?? at, received, clockSkew, late);
    }

    public static readonly Guid Boot = Guid.Parse("0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30");

    public async Task<List<OccupancyEvent>> RowsAsync()
    {
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OccupancyDbContext>();
        return await db.Events.AsNoTracking().OrderBy(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var scope in scopes)
        {
            await scope.DisposeAsync();
        }

        await provider.DisposeAsync();
        if (keepDatabase)
        {
            SqliteConnection.ClearAllPools();
        }
        else
        {
            DeleteDatabase(DatabasePath);
        }
    }

    public static void DeleteDatabase(string path)
    {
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

    private sealed class RecordingHandler(RecordedEvents events) : IIntegrationEventHandler<RoomOccupancyUpdated>
    {
        public Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
        {
            events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class NoiseRecordingHandler(RecordedEvents events) : IIntegrationEventHandler<RoomNoiseUpdated>
    {
        public Task HandleAsync(RoomNoiseUpdated integrationEvent, CancellationToken cancellationToken)
        {
            events.AddNoise(integrationEvent);
            return Task.CompletedTask;
        }
    }
}

internal sealed class RecordedEvents
{
    private readonly ConcurrentQueue<RoomOccupancyUpdated> events = new();
    private readonly ConcurrentQueue<RoomNoiseUpdated> noise = new();

    public IReadOnlyList<RoomOccupancyUpdated> All => events.ToArray();

    /// <summary><see cref="RoomNoiseUpdated"/> events (separate from occupancy events, US-034).</summary>
    public IReadOnlyList<RoomNoiseUpdated> Noise => noise.ToArray();

    public void Add(RoomOccupancyUpdated e) => events.Enqueue(e);

    public void AddNoise(RoomNoiseUpdated e) => noise.Enqueue(e);

    public IReadOnlyList<RoomOccupancyUpdated> For(string roomId) => All.Where(e => e.Occupancy.RoomId == roomId).ToList();
}

internal sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    public IReadOnlyList<string> Entries => entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new Logger(entries);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue($"{logLevel}: {formatter(state, exception)}");
    }
}
