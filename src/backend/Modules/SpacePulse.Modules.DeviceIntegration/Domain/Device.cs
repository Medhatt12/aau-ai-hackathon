using SpacePulse.Modules.DeviceIntegration.Contracts;

namespace SpacePulse.Modules.DeviceIntegration.Domain;

/// <summary>Device registry row (seed-data.md §3). Evidence class comes from here, never from the payload (BR-018).</summary>
internal sealed class RegisteredDevice
{
    public string DeviceId { get; set; } = string.Empty;

    public string RoomId { get; set; } = string.Empty;

    public string EvidenceClass { get; set; } = EvidenceClasses.Simulated;

    public bool Active { get; set; } = true;

    /// <summary>Payload <c>source</c> expected for this device: <c>simulated</c> for SIMULATED, else <c>physical</c>.</summary>
    public string ExpectedSource => EvidenceClass == EvidenceClasses.Simulated ? "simulated" : "physical";
}

internal static class DeviceSeed
{
    private static readonly string[] SeededRooms = ["orion", "vega", "lyra", "nova", "polaris", "cygnus"];

    public static IReadOnlyList<RegisteredDevice> Create() =>
        SeededRooms
            .Select(room => new RegisteredDevice { DeviceId = $"sim-{room}-01", RoomId = room, EvidenceClass = EvidenceClasses.Simulated, Active = true })
            .ToList();
}

/// <summary>
/// Latest accepted device facts (in memory; "Unknown" means nothing valid received since backend start).
/// <paramref name="IndicatorMode"/>/<paramref name="IndicatorReportedAtUtc"/>: last accepted <c>status.indicatorMode</c> and its
/// backend receipt time (mqtt:status@v1 1.0.2, used for Eco/Comfort resync).
/// </summary>
internal sealed record DeviceRuntimeState(
    DateTimeOffset LastSeenUtc,
    string SoftwareVersion,
    bool LastStatusOffline,
    string? IndicatorMode = null,
    DateTimeOffset? IndicatorReportedAtUtc = null);

/// <summary>D1 connection rule (rest-api-v1 §2, mqtt:status@v1 §2, BR-016).</summary>
internal static class DeviceConnectionRule
{
    public static string Evaluate(DeviceRuntimeState? state, DateTimeOffset now, TimeSpan staleThreshold)
    {
        if (state is null)
        {
            return DeviceConnection.Unknown;
        }

        return state.LastStatusOffline || now - state.LastSeenUtc > staleThreshold
            ? DeviceConnection.Offline
            : DeviceConnection.Online;
    }
}
