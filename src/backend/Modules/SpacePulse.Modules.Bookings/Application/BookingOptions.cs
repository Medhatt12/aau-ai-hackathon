using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Bookings.Domain;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary><c>SpacePulse:Organization:*</c> (feat-002 design §3, guidelines §10).</summary>
internal sealed class OrganizationOptions
{
    public const string SectionName = "SpacePulse:Organization";

    /// <summary>IANA time zone id of the organization (default <c>Europe/Vienna</c>).</summary>
    public string TimeZone { get; set; } = "Europe/Vienna";
}

/// <summary><c>SpacePulse:Bookings:*</c> — bookable local hours (BR-005), format <c>HH:mm</c>.</summary>
internal sealed class BookingOptions
{
    public const string SectionName = "SpacePulse:Bookings";
    public const string TimeFormat = "HH:mm";

    public string BookableFrom { get; set; } = "07:00";

    public string BookableTo { get; set; } = "22:00";

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}

/// <summary><c>SpacePulse:Timers:*</c> used by the <c>checkInWindow</c> of a booking (design §6).</summary>
internal sealed class BookingTimerOptions
{
    public const string SectionName = "SpacePulse:Timers";

    [Range(1, 3600)]
    public int CheckInLeadSeconds { get; set; } = 600;

    [Range(1, 3600)]
    public int GracePeriodSeconds { get; set; } = 600;
}

internal sealed class OrganizationOptionsValidator : IValidateOptions<OrganizationOptions>
{
    public ValidateOptionsResult Validate(string? name, OrganizationOptions options) =>
        TimeZoneResolver.TryResolve(options.TimeZone, out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{OrganizationOptions.SectionName}:TimeZone must be a known IANA time zone id (e.g. Europe/Vienna); check that the runtime has time zone data.");
}

internal sealed class BookingOptionsValidator : IValidateOptions<BookingOptions>
{
    public ValidateOptionsResult Validate(string? name, BookingOptions options)
    {
        var failures = new List<string>();
        var fromOk = BookingOptions.TryParseTime(options.BookableFrom, out var from);
        var toOk = BookingOptions.TryParseTime(options.BookableTo, out var to);
        if (!fromOk)
        {
            failures.Add($"{BookingOptions.SectionName}:BookableFrom must be a local time in HH:mm format (e.g. 07:00).");
        }

        if (!toOk)
        {
            failures.Add($"{BookingOptions.SectionName}:BookableTo must be a local time in HH:mm format (e.g. 22:00).");
        }

        if (fromOk && toOk && (from >= to || !BookingRules.IsAligned(new DateTimeOffset(2000, 1, 1, from.Hour, from.Minute, 0, TimeSpan.Zero))
            || !BookingRules.IsAligned(new DateTimeOffset(2000, 1, 1, to.Hour, to.Minute, 0, TimeSpan.Zero))))
        {
            failures.Add($"{BookingOptions.SectionName}:BookableFrom must be before BookableTo and both on 15-minute boundaries.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// Resolves an IANA id. Linux reads tzdata directly; Windows needs ICU for IANA ids, which the host disables
/// (<c>InvariantGlobalization</c>), so a minimal Windows-only fallback keeps local development hosts working.
/// </summary>
internal static class TimeZoneResolver
{
    private static readonly Dictionary<string, string> WindowsFallback = new(StringComparer.Ordinal)
    {
        ["Europe/Vienna"] = "W. Europe Standard Time",
    };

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
