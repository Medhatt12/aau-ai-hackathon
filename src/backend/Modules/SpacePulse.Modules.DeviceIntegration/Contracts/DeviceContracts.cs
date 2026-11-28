using System.Text.Json.Serialization;

namespace SpacePulse.Modules.DeviceIntegration.Contracts;

/// <summary><c>Device</c> resource of D1 <c>GET /api/v1/devices</c> (rest-api-v1 §2).</summary>
public sealed record DeviceDto(
    string DeviceId,
    string RoomId,
    string EvidenceClass,
    string Connection,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? LastSeenUtc,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SoftwareVersion);

public static class DeviceConnection
{
    public const string Online = "Online";
    public const string Offline = "Offline";
    public const string Unknown = "Unknown";
}

public static class EvidenceClasses
{
    public const string Simulated = "SIMULATED";
    public const string HwPhysical = "HW-PHYSICAL";
    public const string HwRemote = "HW-REMOTE";
}

/// <summary>Device list with connection state (D1), sorted by roomId then deviceId; active registry devices only.</summary>
public interface IDeviceQueries
{
    Task<IReadOnlyList<DeviceDto>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Broker connectivity as seen by the MQTT adapter; used by the host <c>mqtt</c> readiness check
/// (rest-api-v1 §4: connected <b>and</b> subscriptions acknowledged).
/// </summary>
public interface IMqttConnectionState
{
    bool IsConnectedAndSubscribed { get; }
}
