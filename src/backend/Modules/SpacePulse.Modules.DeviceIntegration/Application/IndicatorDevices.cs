using Microsoft.Extensions.Options;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;

namespace SpacePulse.Modules.DeviceIntegration.Application;

/// <summary>
/// <see cref="IIndicatorDevices"/> (feat-007-008 design §2): active registry devices with the D1 connection rule and the last
/// reported <c>status.indicatorMode</c>. Pure read of in-memory state (cheap; called once per Energy engine wake-up).
/// </summary>
internal sealed class IndicatorDevices(DeviceRegistry registry, DeviceStateStore store, TimeProvider timeProvider, IOptions<DeviceTimerOptions> timers) : IIndicatorDevices
{
    public IReadOnlyList<IndicatorDeviceDto> List()
    {
        var now = timeProvider.GetUtcNow();
        var threshold = timers.Value.StaleThreshold;
        return registry.All
            .Where(d => d.Active)
            .OrderBy(d => d.RoomId, StringComparer.Ordinal)
            .ThenBy(d => d.DeviceId, StringComparer.Ordinal)
            .Select(d => ToDto(d, store.Get(d.DeviceId), now, threshold))
            .ToList();
    }

    public IndicatorDeviceDto? FindByRoom(string roomId)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        var device = registry.All
            .Where(d => d.Active && string.Equals(d.RoomId, roomId, StringComparison.Ordinal))
            .OrderBy(d => d.DeviceId, StringComparer.Ordinal)
            .FirstOrDefault();
        return device is null ? null : ToDto(device, store.Get(device.DeviceId), timeProvider.GetUtcNow(), timers.Value.StaleThreshold);
    }

    private static IndicatorDeviceDto ToDto(RegisteredDevice device, DeviceRuntimeState? state, DateTimeOffset now, TimeSpan threshold) =>
        new(
            device.RoomId,
            device.DeviceId,
            device.EvidenceClass,
            DeviceConnectionRule.Evaluate(state, now, threshold),
            state?.IndicatorMode,
            state?.IndicatorReportedAtUtc);
}
