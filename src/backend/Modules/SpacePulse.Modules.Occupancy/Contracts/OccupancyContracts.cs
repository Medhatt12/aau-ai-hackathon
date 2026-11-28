namespace SpacePulse.Modules.Occupancy.Contracts;

/// <summary>Current occupancy of a room (BR-016: <see cref="Unknown"/> is never mapped to <see cref="Vacant"/>).</summary>
public enum OccupancyState
{
    Occupied,
    Vacant,
    Unknown,
}

/// <summary>Why a room is <see cref="OccupancyState.Unknown"/> (design §3; <see cref="SensorUnknown"/> = device-sent <c>unknown</c>).</summary>
public enum UnknownReason
{
    NoSensor,
    Stale,
    DeviceOffline,
    SensorUnknown,
}

/// <summary>Active registry assignment pushed by DeviceIntegration at startup (design §1, sensor assignment push).</summary>
public sealed record RoomSensor(string RoomId, string DeviceId, string EvidenceClass);

/// <summary>
/// One accepted telemetry message with an <c>occupancy</c> body (mqtt:telemetry@v1 §4 steps 7–8, design §2.1).
/// <paramref name="ReceivedAtUtc"/> is the backend receipt time (authoritative, ADR-0006).
/// </summary>
public sealed record OccupancyObservation(
    string DeviceId,
    string RoomId,
    Guid BootId,
    OccupancyState State,
    DateTimeOffset EventAtUtc,
    DateTimeOffset DeviceTimeUtc,
    DateTimeOffset ReceivedAtUtc,
    bool ClockSkew,
    bool Late);

/// <summary>Accepted, non-retained <c>offline</c> status of a device.</summary>
public sealed record DeviceOfflineNotice(string DeviceId, string RoomId, Guid BootId, DateTimeOffset ReceivedAtUtc);

/// <summary>Ordering reject of a registered device; <paramref name="RejectReason"/> is <c>out_of_order</c> or <c>stale_boot</c>.</summary>
public sealed record QualityIncident(string DeviceId, string RoomId, Guid BootId, DateTimeOffset ReceivedAtUtc, string RejectReason);

/// <summary>Implemented by Occupancy, called by DeviceIntegration (design §1.1).</summary>
public interface IOccupancyIngestion
{
    void ConfigureSensors(IReadOnlyCollection<RoomSensor> sensors);

    /// <summary>ARCH-DEC-ITER02-21: since = connected + subscribed time; <c>null</c> while disconnected.</summary>
    void ReportListening(DateTimeOffset? listeningSinceUtc);

    Task RecordObservationAsync(OccupancyObservation observation, CancellationToken ct);

    Task RecordDeviceOfflineAsync(DeviceOfflineNotice notice, CancellationToken ct);

    Task RecordQualityIncidentAsync(QualityIncident incident, CancellationToken ct);
}

/// <summary>Current occupancy of one room as shown on the board (design §6.3).</summary>
public sealed record RoomOccupancyDto(
    string RoomId,
    OccupancyState State,
    UnknownReason? UnknownReason,
    string? EvidenceClass,
    DateTimeOffset? LastUpdatedUtc,
    DateTimeOffset? ReceivedAtUtc);

/// <summary>Current occupancy; staleness is applied on read (design §3.3).</summary>
public interface IOccupancyQueries
{
    RoomOccupancyDto GetCurrent(string roomId);
}

/// <summary>
/// Evidence summary of one room for <c>[FromUtc, ToUtc]</c> (design §3.4).
/// <paramref name="QualityFlags"/> ⊆ {ClockSkew, Late, OutOfOrder, Reboot, LateOccupied}.
/// </summary>
public sealed record OccupancyWindowSummary(
    string RoomId,
    DateTimeOffset FromUtc,
    DateTimeOffset ToUtc,
    bool HasSensor,
    double KnownCoverage,
    bool EverOccupied,
    DateTimeOffset? FirstOccupiedReceivedAtUtc,
    OccupancyState StateAtEnd,
    IReadOnlyList<string> QualityFlags);

/// <summary>
/// Quality flag names of <see cref="OccupancyWindowSummary.QualityFlags"/> (design §3.4, ARCH-DEC-ITER02-28). Single source
/// for Occupancy (producer) and the Bookings ghost classifier (consumer): every constant makes a window Unverified.
/// </summary>
public static class OccupancyQualityFlags
{
    public const string ClockSkew = "ClockSkew";
    public const string Late = "Late";
    public const string OutOfOrder = "OutOfOrder";
    public const string Reboot = "Reboot";
    public const string LateOccupied = "LateOccupied";

    /// <summary>All flags in a stable order.</summary>
    public static IReadOnlyList<string> All { get; } = [ClockSkew, Late, OutOfOrder, Reboot, LateOccupied];
}

public interface IOccupancyHistory
{
    Task<OccupancyWindowSummary> GetWindowSummaryAsync(string roomId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

/// <summary>ARCH-DEC-ITER02-21: since when MQTT ingestion has been continuously connected + subscribed (<c>null</c> = not listening).</summary>
public interface IIngestionStatus
{
    DateTimeOffset? ListeningSinceUtc { get; }
}

/// <summary>Single source of the stale threshold (<c>SpacePulse:Timers:StaleThresholdSeconds</c>, 15–120, default 30).</summary>
public interface IOccupancySettings
{
    int StaleThresholdSeconds { get; }

    int DefaultStaleThresholdSeconds { get; }
}

/// <summary>Integration event after every applied observation, offline notice and stale transition (design §1.2).</summary>
public sealed record RoomOccupancyUpdated(RoomOccupancyDto Occupancy, bool StateChanged);
