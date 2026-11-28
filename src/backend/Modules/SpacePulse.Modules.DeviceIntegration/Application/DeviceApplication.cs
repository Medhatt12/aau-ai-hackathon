using System.Collections.Frozen;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.DeviceIntegration.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.DeviceIntegration.Application;

/// <summary><c>SpacePulse:Timers:*</c> values used by this module.</summary>
internal sealed class DeviceTimerOptions
{
    public const string SectionName = "SpacePulse:Timers";

    /// <summary>Same key and range as Occupancy (15–120, ARCH-DEC-ITER02-23); also the <c>late</c> threshold (design §2.1).</summary>
    [Range(15, 120)]
    public int StaleThresholdSeconds { get; set; } = 30;

    public TimeSpan StaleThreshold => TimeSpan.FromSeconds(StaleThresholdSeconds);
}

/// <summary>In-memory snapshot of the device registry (loaded from <c>device_devices</c> at startup).</summary>
internal sealed class DeviceRegistry
{
    private volatile FrozenDictionary<string, RegisteredDevice> devices = FrozenDictionary<string, RegisteredDevice>.Empty;

    public IReadOnlyCollection<RegisteredDevice> All => devices.Values;

    public void Load(IEnumerable<RegisteredDevice> entries) =>
        devices = entries.ToFrozenDictionary(d => d.DeviceId, StringComparer.Ordinal);

    public RegisteredDevice? Find(string deviceId) => devices.GetValueOrDefault(deviceId);
}

/// <summary>Latest accepted runtime facts per device (thread-safe; replaced atomically per message).</summary>
internal sealed class DeviceStateStore
{
    private readonly ConcurrentDictionary<string, DeviceRuntimeState> states = new(StringComparer.Ordinal);

    public DeviceRuntimeState? Get(string deviceId) => states.GetValueOrDefault(deviceId);

    public void Set(string deviceId, DeviceRuntimeState state) => states[deviceId] = state;
}

internal sealed class DeviceQueries(DeviceRegistry registry, DeviceStateStore store, TimeProvider timeProvider, IOptions<DeviceTimerOptions> timers) : IDeviceQueries
{
    public Task<IReadOnlyList<DeviceDto>> ListAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var threshold = timers.Value.StaleThreshold;
        IReadOnlyList<DeviceDto> result = registry.All
            .Where(d => d.Active)
            .OrderBy(d => d.RoomId, StringComparer.Ordinal)
            .ThenBy(d => d.DeviceId, StringComparer.Ordinal)
            .Select(d =>
            {
                var state = store.Get(d.DeviceId);
                return new DeviceDto(
                    d.DeviceId,
                    d.RoomId,
                    d.EvidenceClass,
                    DeviceConnectionRule.Evaluate(state, now, threshold),
                    state?.LastSeenUtc,
                    state?.SoftwareVersion);
            })
            .ToList();
        return Task.FromResult(result);
    }
}

/// <summary>Applies DeviceIntegration migrations, upserts the seeded registry and loads it into memory.</summary>
internal sealed partial class DeviceIntegrationInitializer(
    DeviceIntegrationDbContext db,
    DeviceRegistry registry,
    IOccupancyIngestion occupancy,
    ILogger<DeviceIntegrationInitializer> logger) : IModuleInitializer
{
    public int Order => ModuleOrder.DeviceIntegration;

    public string ModuleName => "DeviceIntegration";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        var existing = await db.Devices.ToDictionaryAsync(d => d.DeviceId, StringComparer.Ordinal, cancellationToken);
        foreach (var seed in DeviceSeed.Create())
        {
            if (existing.ContainsKey(seed.DeviceId))
            {
                continue; // registry rows may be re-assigned/deactivated later (seed-data §3); never overwrite.
            }

            db.Devices.Add(seed);
        }

        await db.SaveChangesAsync(cancellationToken);
        var all = await db.Devices.AsNoTracking().ToListAsync(cancellationToken);
        registry.Load(all);
        var activeCount = all.Count(d => d.Active);
        LogLoaded(logger, all.Count, activeCount);

        // Design §1 sensor assignment push: in-memory only; rooms without an active device stay Unknown/NoSensor (Atlas).
        occupancy.ConfigureSensors(all.Where(d => d.Active).Select(d => new RoomSensor(d.RoomId, d.DeviceId, d.EvidenceClass)).ToList());
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Device registry loaded: {DeviceCount} devices ({ActiveCount} active)")]
    private static partial void LogLoaded(ILogger logger, int deviceCount, int activeCount);
}
