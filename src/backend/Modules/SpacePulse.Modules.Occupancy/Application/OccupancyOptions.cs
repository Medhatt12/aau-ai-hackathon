using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Occupancy.Application;

/// <summary>
/// <c>SpacePulse:Timers:StaleThresholdSeconds</c> (design §7). Range 15–120 (ARCH-DEC-ITER02-23, SR-REL-07): a large value
/// would let one Vacant message cover a whole check-in window (fail-open by configuration).
/// </summary>
internal sealed class OccupancyTimerOptions
{
    public const string SectionName = "SpacePulse:Timers";
    public const int DefaultStaleThresholdSeconds = 30;

    [Range(15, 120)]
    public int StaleThresholdSeconds { get; set; } = DefaultStaleThresholdSeconds;

    public TimeSpan StaleThreshold => TimeSpan.FromSeconds(StaleThresholdSeconds);
}

/// <summary><c>SpacePulse:Occupancy:*</c> (design §7).</summary>
internal sealed class OccupancyOptions
{
    public const string SectionName = "SpacePulse:Occupancy";

    /// <summary>Tick of <c>OccupancyStaleSweeper</c> (push of stale transitions). Default 1 s, range 1–5.</summary>
    [Range(1, 5)]
    public int StaleSweepIntervalSeconds { get; set; } = 1;
}

internal sealed class OccupancySettings(IOptions<OccupancyTimerOptions> timers) : IOccupancySettings
{
    public int StaleThresholdSeconds => timers.Value.StaleThresholdSeconds;

    public int DefaultStaleThresholdSeconds => OccupancyTimerOptions.DefaultStaleThresholdSeconds;

    public TimeSpan StaleThreshold => timers.Value.StaleThreshold;
}
