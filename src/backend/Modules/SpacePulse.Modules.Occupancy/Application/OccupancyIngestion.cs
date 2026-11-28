using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using SpacePulse.Modules.Occupancy.Infrastructure;

namespace SpacePulse.Modules.Occupancy.Application;

/// <summary>
/// <see cref="IOccupancyIngestion"/> (design §3.2) and <see cref="IIngestionStatus"/> (ARCH-DEC-ITER02-21a). Singleton.
/// Per room: insert the evidence row (one short <c>SaveChanges</c>), then update memory, then publish
/// <see cref="RoomOccupancyUpdated"/> — all under the room's gate, so events of a room are ordered and exactly one
/// event is published per applied message.
/// </summary>
internal sealed partial class OccupancyIngestion(
    RoomOccupancyStore store,
    OccupancySettings settings,
    IServiceScopeFactory scopeFactory,
    IIntegrationEventPublisher publisher,
    TimeProvider timeProvider,
    ILogger<OccupancyIngestion> logger) : IOccupancyIngestion, IIngestionStatus
{
    private readonly Lock listeningGate = new();
    private DateTimeOffset? listeningSinceUtc;

    public DateTimeOffset? ListeningSinceUtc
    {
        get
        {
            lock (listeningGate)
            {
                return listeningSinceUtc;
            }
        }
    }

    public void ConfigureSensors(IReadOnlyCollection<RoomSensor> sensors)
    {
        ArgumentNullException.ThrowIfNull(sensors);
        foreach (var deviceId in store.Configure(sensors))
        {
            LogSecondSensorIgnored(logger, deviceId);
        }

        LogSensorsConfigured(logger, store.All.Count);
    }

    public void ReportListening(DateTimeOffset? listeningSinceUtc)
    {
        lock (listeningGate)
        {
            this.listeningSinceUtc = listeningSinceUtc;
        }
    }

    public async Task RecordNoiseAsync(NoiseObservation observation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var room = SensorRoomOf(observation.RoomId, observation.DeviceId, "noise");
        if (room is null)
        {
            return;
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            // Memory only, no DB row (ARCH-DEC-ITER03-8). A value received before the current one is ignored.
            if (room.Noise is { } previous && observation.ReceivedAtUtc < previous.ReceivedAtUtc)
            {
                return;
            }

            room.Noise = new RoomNoiseSnapshot(observation.LevelDbA, observation.Calibrated, observation.ReceivedAtUtc, UnknownPublished: false);
            await publisher.PublishAsync(new RoomNoiseUpdated(room.RoomId), ct);
        }
        finally
        {
            room.Gate.Release();
        }
    }

    public async Task RecordObservationAsync(OccupancyObservation observation, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(observation);
        var room = SensorRoomOf(observation.RoomId, observation.DeviceId, "observation");
        if (room is null)
        {
            return;
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            var previous = room.Current;
            var applied = CurrentOccupancyRules.IsApplied(previous, observation.EventAtUtc, observation.Late);
            await InsertAsync(
                new OccupancyEvent
                {
                    RoomId = room.RoomId,
                    DeviceId = observation.DeviceId,
                    BootId = observation.BootId,
                    Kind = OccupancyEventKind.Observation,
                    State = observation.State,
                    EvidenceClass = room.EvidenceClass,
                    EventAtUtc = observation.EventAtUtc,
                    DeviceTimeUtc = observation.DeviceTimeUtc,
                    ReceivedAtUtc = observation.ReceivedAtUtc,
                    Applied = applied,
                    ClockSkew = observation.ClockSkew,
                    Late = observation.Late,
                    OutOfOrder = !observation.Late && !applied,
                },
                ct);

            if (!applied)
            {
                return;
            }

            var next = CurrentOccupancyRules.Apply(previous, observation.State, observation.EventAtUtc, observation.ReceivedAtUtc);
            await CommitAndPublishAsync(room, previous, next, ct);
        }
        finally
        {
            room.Gate.Release();
        }
    }

    public async Task RecordDeviceOfflineAsync(DeviceOfflineNotice notice, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var room = SensorRoomOf(notice.RoomId, notice.DeviceId, "offline");
        if (room is null)
        {
            return;
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            await InsertAsync(
                new OccupancyEvent
                {
                    RoomId = room.RoomId,
                    DeviceId = notice.DeviceId,
                    BootId = notice.BootId,
                    Kind = OccupancyEventKind.Offline,
                    EvidenceClass = room.EvidenceClass,
                    ReceivedAtUtc = notice.ReceivedAtUtc,
                    Applied = true,
                },
                ct);

            var previous = room.Current;
            await CommitAndPublishAsync(room, previous, CurrentOccupancyRules.Offline(previous), ct);
        }
        finally
        {
            room.Gate.Release();
        }
    }

    public async Task RecordQualityIncidentAsync(QualityIncident incident, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(incident);
        var room = SensorRoomOf(incident.RoomId, incident.DeviceId, "incident");
        if (room is null)
        {
            return;
        }

        if (!OccupancyRejectReasons.IsKnown(incident.RejectReason))
        {
            LogUnexpectedIncident(logger, incident.DeviceId);
            return;
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            // Evidence only: no state change, no event.
            await InsertAsync(
                new OccupancyEvent
                {
                    RoomId = room.RoomId,
                    DeviceId = incident.DeviceId,
                    BootId = incident.BootId,
                    Kind = OccupancyEventKind.Rejected,
                    EvidenceClass = room.EvidenceClass,
                    ReceivedAtUtc = incident.ReceivedAtUtc,
                    OutOfOrder = true,
                    RejectReason = incident.RejectReason,
                },
                ct);
        }
        finally
        {
            room.Gate.Release();
        }
    }

    /// <summary>Sweeper path (design §3.3): publish the stale transition of a room exactly once. No DB row.</summary>
    public async Task<bool> PublishStaleIfDueAsync(SensorRoom room, CancellationToken ct)
    {
        var threshold = settings.StaleThreshold;
        if (room.Current.StalePublished || !CurrentOccupancyRules.IsStale(room.Current, timeProvider.GetUtcNow(), threshold))
        {
            return false; // cheap pre-check without the gate
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            var current = room.Current;
            var now = timeProvider.GetUtcNow();
            if (current.StalePublished || !CurrentOccupancyRules.IsStale(current, now, threshold))
            {
                return false;
            }

            var next = current with { StalePublished = true };
            room.Current = next;
            await publisher.PublishAsync(new RoomOccupancyUpdated(OccupancyQueries.ToDto(room, next, now, threshold), StateChanged: true), ct);
            return true;
        }
        finally
        {
            room.Gate.Release();
        }
    }

    /// <summary>Sweeper path (ARCH-DEC-ITER03-9): publish the noise → Unknown transition of a room exactly once. No DB row.</summary>
    public async Task<bool> PublishNoiseUnknownIfDueAsync(SensorRoom room, CancellationToken ct)
    {
        if (room.Noise is not { UnknownPublished: false } candidate || !NoiseClassifier.IsUnknown(candidate, timeProvider.GetUtcNow()))
        {
            return false; // cheap pre-check without the gate
        }

        await room.Gate.WaitAsync(ct);
        try
        {
            if (room.Noise is not { UnknownPublished: false } current || !NoiseClassifier.IsUnknown(current, timeProvider.GetUtcNow()))
            {
                return false;
            }

            room.Noise = current with { UnknownPublished = true };
            await publisher.PublishAsync(new RoomNoiseUpdated(room.RoomId), ct);
            return true;
        }
        finally
        {
            room.Gate.Release();
        }
    }

    private SensorRoom? SensorRoomOf(string roomId, string deviceId, string kind)
    {
        var room = store.Find(roomId);
        if (room is not null && string.Equals(room.DeviceId, deviceId, StringComparison.Ordinal))
        {
            return room;
        }

        // Defensive (DeviceIntegration already checked the registry): IDs only, no payload.
        LogNotSensor(logger, kind, deviceId);
        return null;
    }

    private async Task InsertAsync(OccupancyEvent row, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OccupancyDbContext>();
        db.Events.Add(row);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Called after the row is committed: memory update, then exactly one event.</summary>
    private async Task CommitAndPublishAsync(SensorRoom room, RoomOccupancySnapshot previous, RoomOccupancySnapshot next, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var threshold = settings.StaleThreshold;
        var before = CurrentOccupancyRules.Effective(previous, now, threshold);
        room.Current = next;
        var dto = OccupancyQueries.ToDto(room, next, now, threshold);
        await publisher.PublishAsync(new RoomOccupancyUpdated(dto, StateChanged: before != (dto.State, dto.UnknownReason)), ct);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Occupancy sensors configured: {RoomCount} sensor rooms")]
    private static partial void LogSensorsConfigured(ILogger logger, int roomCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Occupancy: second active device for a room ignored: deviceId={DeviceId}")]
    private static partial void LogSecondSensorIgnored(ILogger logger, string deviceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Occupancy {Kind} ignored: device is not the room's configured sensor: deviceId={DeviceId}")]
    private static partial void LogNotSensor(ILogger logger, string kind, string deviceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Occupancy quality incident with unexpected reason ignored: deviceId={DeviceId}")]
    private static partial void LogUnexpectedIncident(ILogger logger, string deviceId);
}
