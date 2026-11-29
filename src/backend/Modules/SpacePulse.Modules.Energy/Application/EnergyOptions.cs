using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Energy.Domain;

namespace SpacePulse.Modules.Energy.Application;

/// <summary><c>SpacePulse:Timers:Eco*</c> (feat-007-008 design §4.3; validated at startup).</summary>
internal sealed class EnergyTimerOptions
{
    public const string SectionName = "SpacePulse:Timers";
    public const int DefaultEcoVacantDelaySeconds = 600;
    public const int DefaultEcoMinIntervalSeconds = 300;
    public const int DefaultEcoLookaheadSeconds = 900;

    /// <summary>D: Vacant duration before Eco.</summary>
    [Range(30, 3600)]
    public int EcoVacantDelaySeconds { get; set; } = DefaultEcoVacantDelaySeconds;

    /// <summary>M: minimum interval between two Eco decisions (anti-flapping).</summary>
    [Range(30, 3600)]
    public int EcoMinIntervalSeconds { get; set; } = DefaultEcoMinIntervalSeconds;

    /// <summary>L: booking lookahead (pre-conditioning).</summary>
    [Range(60, 3600)]
    public int EcoLookaheadSeconds { get; set; } = DefaultEcoLookaheadSeconds;

    public EcoTimers ToTimers() => new(
        TimeSpan.FromSeconds(EcoVacantDelaySeconds),
        TimeSpan.FromSeconds(EcoMinIntervalSeconds),
        TimeSpan.FromSeconds(EcoLookaheadSeconds));
}

/// <summary><c>SpacePulse:Energy:*</c> (design §4.3).</summary>
internal sealed class EnergyOptions
{
    public const string SectionName = "SpacePulse:Energy";

    [Range(1, 5)]
    public int TickIntervalSeconds { get; set; } = 1;

    /// <summary>Default power delta per room (configured assumption).</summary>
    [Range(0.01d, 100d)]
    public double PowerDeltaKw { get; set; } = 0.5;

    /// <summary>Optional per-room override (<c>SpacePulse:Energy:RoomPowerDeltaKw:{roomId}</c>), 0.01–100.</summary>
    public Dictionary<string, double> RoomPowerDeltaKw { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Placeholder emission factor (ASSUMPTION, OQ-ITER04-H1).</summary>
    [Range(0d, 2d)]
    public double EmissionFactorKgPerKwh { get; set; } = 0.2;

    public double PowerDeltaFor(string roomId) => RoomPowerDeltaKw.TryGetValue(roomId, out var value) ? value : PowerDeltaKw;
}

internal sealed class EnergyOptionsValidator : IValidateOptions<EnergyOptions>
{
    public ValidateOptionsResult Validate(string? name, EnergyOptions options)
    {
        var invalid = options.RoomPowerDeltaKw.Where(p => !(p.Value >= 0.01 && p.Value <= 100)).Select(p => p.Key).ToList();
        return invalid.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{EnergyOptions.SectionName}:RoomPowerDeltaKw values must be between 0.01 and 100 (invalid: {string.Join(", ", invalid)}).");
    }
}

/// <summary><c>SpacePulse:Organization:TimeZone</c> as read by Energy (same key as Bookings; KPI period = org-local day).</summary>
internal sealed class EnergyOrganizationOptions
{
    public const string SectionName = "SpacePulse:Organization";

    public string TimeZone { get; set; } = "Europe/Vienna";
}

internal sealed class EnergyOrganizationOptionsValidator : IValidateOptions<EnergyOrganizationOptions>
{
    public ValidateOptionsResult Validate(string? name, EnergyOrganizationOptions options) =>
        OrganizationTimeZone.TryResolve(options.TimeZone, out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{EnergyOrganizationOptions.SectionName}:TimeZone must be a known IANA time zone id (e.g. Europe/Vienna).");
}

/// <summary>Resolved organization time zone (IANA id kept for the wire).</summary>
internal sealed class OrganizationTimeZone(string id, TimeZoneInfo zone)
{
    private static readonly Dictionary<string, string> WindowsFallback = new(StringComparer.Ordinal)
    {
        ["Europe/Vienna"] = "W. Europe Standard Time",
    };

    public string Id { get; } = id;

    public TimeZoneInfo Zone { get; } = zone;

    /// <summary>UTC instant of 00:00 of the org-local date of <paramref name="instant"/> (DST-safe, as Bookings' board rule).</summary>
    public DateTimeOffset StartOfLocalDay(DateTimeOffset instant)
    {
        var localMidnight = TimeZoneInfo.ConvertTime(instant, Zone).Date;
        while (Zone.IsInvalidTime(localMidnight))
        {
            localMidnight = localMidnight.AddMinutes(30); // zones with a DST jump at midnight
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localMidnight, DateTimeKind.Unspecified), Zone), TimeSpan.Zero);
    }

    /// <summary>Same resolution rules as Bookings (Linux tzdata; Windows hosts with invariant globalization use a fallback).</summary>
    public static bool TryResolve(string? id, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        if (TryFind(id, out zone))
        {
            return true;
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId) && TryFind(windowsId, out zone))
        {
            return true;
        }

        return OperatingSystem.IsWindows() && WindowsFallback.TryGetValue(id, out var fallback) && TryFind(fallback, out zone);
    }

    private static bool TryFind(string id, out TimeZoneInfo zone)
    {
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            zone = TimeZoneInfo.Utc;
            return false;
        }
    }
}
