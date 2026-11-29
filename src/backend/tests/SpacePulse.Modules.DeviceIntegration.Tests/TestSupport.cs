using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.DeviceIntegration.Application;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.DeviceIntegration.Ingestion;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>Shared contract fixtures (linked from docs/architecture/contracts/fixtures) and an in-memory ingestion harness.</summary>
internal static class Fixtures
{
    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures", name);

    public static byte[] Bytes(string name) => File.ReadAllBytes(Path(name));

    public static IEnumerable<string> All(string pattern) =>
        Directory.EnumerateFiles(System.IO.Path.Combine(AppContext.BaseDirectory, "fixtures"), pattern).Select(System.IO.Path.GetFileName).Order(StringComparer.Ordinal)!;

    /// <summary>Loads a JSON fixture, applies a mutation and re-serialises it.</summary>
    public static byte[] Mutate(string name, Action<JsonObject> mutate)
    {
        var node = JsonNode.Parse(Bytes(name))!.AsObject();
        mutate(node);
        return Encoding.UTF8.GetBytes(node.ToJsonString());
    }

    public static string StatusTopic(string deviceId) => $"spacepulse/v1/aau/devices/{deviceId}/status";

    public static string TelemetryTopic(string deviceId) => $"spacepulse/v1/aau/devices/{deviceId}/telemetry";

    public static string AckTopic(string deviceId) => $"spacepulse/v1/aau/devices/{deviceId}/ack";
}

/// <summary>Records every published integration event (thread-safe).</summary>
internal sealed class RecordingEvents : IIntegrationEventPublisher
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<object> events = new();

    public IReadOnlyList<object> All => events.ToArray();

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : class
    {
        events.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}

internal sealed class IngestionHarness
{
    public static readonly DateTimeOffset Start = new(2026, 11, 27, 9, 40, 0, 500, TimeSpan.Zero);

    public IngestionHarness(params RegisteredDevice[] extraDevices)
    {
        Registry.Load(DeviceSeed.Create().Concat(extraDevices));
        Pipeline = new DeviceIngestionPipeline(Registry, Store, Occupancy, Events, Options.Create(Timers), Time, new LoggerFactory([Logs]).CreateLogger<DeviceIngestionPipeline>());
        Queries = new DeviceQueries(Registry, Store, Time, Options.Create(Timers));
        Indicators = new IndicatorDevices(Registry, Store, Time, Options.Create(Timers));
    }

    /// <summary>Integration events published by the pipeline (FEAT-007: <c>IndicatorAckReceived</c>).</summary>
    public RecordingEvents Events { get; } = new();

    public IndicatorDevices Indicators { get; }

    public FakeTimeProvider Time { get; } = new(Start);

    public DeviceTimerOptions Timers { get; } = new() { StaleThresholdSeconds = 30 };

    /// <summary>Records every call DeviceIntegration makes into Occupancy (design §2.1 row decisions).</summary>
    public RecordingOccupancyIngestion Occupancy { get; } = new();

    public DeviceRegistry Registry { get; } = new();

    public DeviceStateStore Store { get; } = new();

    public ListLoggerProvider Logs { get; } = new();

    public DeviceIngestionPipeline Pipeline { get; }

    public DeviceQueries Queries { get; }

    public Task<IngestionResult> PublishAsync(string topic, byte[] payload, bool retained = false) =>
        Pipeline.HandleAsync(new DeviceMessage(topic, payload, retained), CancellationToken.None);

    public Task<IngestionResult> PublishFixtureAsync(string topic, string fixture, bool retained = false) => PublishAsync(topic, Fixtures.Bytes(fixture), retained);

    public async Task<DeviceDto> DeviceAsync(string deviceId) =>
        (await Queries.ListAsync(CancellationToken.None)).Single(d => d.DeviceId == deviceId);
}

internal sealed class ListLoggerProvider : ILoggerProvider
{
    private readonly List<string> entries = [];
    private readonly Lock gate = new();

    public IReadOnlyList<string> Entries
    {
        get
        {
            lock (gate)
            {
                return entries.ToList();
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new ListLogger(this);

    public void Dispose()
    {
    }

    private sealed class ListLogger(ListLoggerProvider owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (owner.gate)
            {
                owner.entries.Add(formatter(state, exception));
            }
        }
    }
}
