using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Energy.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Energy.Application;

/// <summary>In-memory <c>energy</c> snapshot per room; written only by the engine, read by Host/Realtime and E1.</summary>
internal sealed class RoomEnergySnapshots : IRoomEnergyQueries
{
    private readonly ConcurrentDictionary<string, RoomEnergyDto> rooms = new(StringComparer.Ordinal);

    public RoomEnergyDto? Get(string roomId)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        return rooms.GetValueOrDefault(roomId);
    }

    /// <summary>Stores the value; <c>true</c> if it differs from the previous one.</summary>
    public bool Set(RoomEnergyDto value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var previous = rooms.GetValueOrDefault(value.RoomId);
        rooms[value.RoomId] = value;
        return previous != value;
    }

    public bool Remove(string roomId) => rooms.TryRemove(roomId, out _);
}

/// <summary>One engine input (design §4.1). Handlers only enqueue.</summary>
internal abstract record EnergyInput(string RoomId);

internal sealed record OccupancyInput(string RoomId, OccupancyState State) : EnergyInput(RoomId);

internal sealed record BookingInput(string RoomId) : EnergyInput(RoomId);

internal sealed record AckInput(IndicatorAckReceived Ack) : EnergyInput(Ack.RoomId);

/// <summary>
/// Bounded (256, drop-oldest) single-reader queue; lost inputs are recovered by the tick and retries (D7). Every dropped
/// input is counted (<c>energy_inputs_dropped_total{kind}</c>, SEC-I4-02 / SEC-REQ-16 pattern) and reported by a warning at
/// most once per <see cref="WarningInterval"/> (with the number dropped since the last warning).
/// </summary>
internal sealed partial class EnergyInputQueue
{
    public const int Capacity = 256;

    public static readonly TimeSpan WarningInterval = TimeSpan.FromSeconds(10);

    // CR-I4-12: same meter name as EnergyEngine ("SpacePulse.Energy"); meters are matched by name by listeners/exporters.
    public const string MeterName = "SpacePulse.Energy";

    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Dropped = Meter.CreateCounter<long>("energy_inputs_dropped_total");

    private readonly Channel<EnergyInput> channel;
    private readonly TimeProvider time;
    private readonly ILogger<EnergyInputQueue> logger;
    private readonly Lock warningLock = new();
    private long droppedTotal;
    private long droppedSinceWarning;
    private DateTimeOffset? lastWarningAtUtc;

    public EnergyInputQueue(TimeProvider time, ILogger<EnergyInputQueue> logger)
    {
        this.time = time;
        this.logger = logger;
        channel = Channel.CreateBounded<EnergyInput>(
            new BoundedChannelOptions(Capacity) { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.DropOldest },
            OnDropped);
    }

    public ChannelReader<EnergyInput> Reader => channel.Reader;

    /// <summary>Inputs dropped since start (the queue was full).</summary>
    public long DroppedTotal => Interlocked.Read(ref droppedTotal);

    public void Enqueue(EnergyInput input) => channel.Writer.TryWrite(input);

    private void OnDropped(EnergyInput input)
    {
        var kind = input switch
        {
            OccupancyInput => "occupancy",
            BookingInput => "booking",
            AckInput => "ack",
            _ => "other",
        };
        Interlocked.Increment(ref droppedTotal);
        Dropped.Add(1, new KeyValuePair<string, object?>("kind", kind));

        long count;
        lock (warningLock)
        {
            droppedSinceWarning++;
            var now = time.GetUtcNow();
            if (lastWarningAtUtc is { } last && now - last < WarningInterval)
            {
                return;
            }

            lastWarningAtUtc = now;
            count = droppedSinceWarning;
            droppedSinceWarning = 0;
        }

        LogDropped(logger, count, kind, Capacity);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Energy input queue full: {Count} input(s) dropped (latest kind={Kind}, capacity={Capacity}); recovered by the tick and retries")]
    private static partial void LogDropped(ILogger logger, long count, string kind, int capacity);
}

internal sealed class OccupancyEnergyHandler(EnergyInputQueue queue) : IIntegrationEventHandler<RoomOccupancyUpdated>
{
    public Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        queue.Enqueue(new OccupancyInput(integrationEvent.Occupancy.RoomId, integrationEvent.Occupancy.State));
        return Task.CompletedTask;
    }
}

internal sealed class BookingEnergyHandler(EnergyInputQueue queue) : IIntegrationEventHandler<BookingChanged>
{
    public Task HandleAsync(BookingChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        queue.Enqueue(new BookingInput(integrationEvent.RoomId));
        return Task.CompletedTask;
    }
}

/// <summary>Runs on the MQTT receive path: must only enqueue (ARCH-DEC-ITER04-3, MQTTnet PUBACK deadlock).</summary>
internal sealed class AckEnergyHandler(EnergyInputQueue queue) : IIntegrationEventHandler<IndicatorAckReceived>
{
    public Task HandleAsync(IndicatorAckReceived integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        queue.Enqueue(new AckInput(integrationEvent));
        return Task.CompletedTask;
    }
}

/// <summary>E2 <c>GET /settings/eco-timers</c>: effective D/M/L + overrides (BR-014, US-020-AC9).</summary>
internal sealed class EcoTimersQuery(IOptions<EnergyTimerOptions> timers)
{
    public EcoTimersDto Get()
    {
        var t = timers.Value;
        var overrides = new List<string>();
        if (t.EcoVacantDelaySeconds != EnergyTimerOptions.DefaultEcoVacantDelaySeconds)
        {
            overrides.Add("ecoVacantDelaySeconds");
        }

        if (t.EcoMinIntervalSeconds != EnergyTimerOptions.DefaultEcoMinIntervalSeconds)
        {
            overrides.Add("ecoMinIntervalSeconds");
        }

        if (t.EcoLookaheadSeconds != EnergyTimerOptions.DefaultEcoLookaheadSeconds)
        {
            overrides.Add("ecoLookaheadSeconds");
        }

        return new EcoTimersDto(t.EcoVacantDelaySeconds, t.EcoMinIntervalSeconds, t.EcoLookaheadSeconds, overrides);
    }
}

/// <summary>Applies the Energy migrations (order 70, after Bookings).</summary>
internal sealed class EnergyInitializer(EnergyDbContext db) : IModuleInitializer
{
    public int Order => ModuleOrder.Energy;

    public string ModuleName => "Energy";

    public Task InitializeAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}
