using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SpacePulse.BuildingBlocks.Persistence;

/// <summary>
/// ADR-0004: persisted instants are stored as UTC unix milliseconds in an SQLite <c>INTEGER</c> column
/// (sortable/comparable in SQL; avoids EF SQLite <c>DateTimeOffset</c> ordering limits). Read back as UTC (offset 0).
/// </summary>
public sealed class UnixMillisecondsDateTimeOffsetConverter()
    : ValueConverter<DateTimeOffset, long>(
        value => value.ToUnixTimeMilliseconds(),
        value => DateTimeOffset.FromUnixTimeMilliseconds(value));

/// <summary>Model conventions shared by every module DbContext.</summary>
public static class SpacePulseModelConventions
{
    /// <summary>Call from <c>ConfigureConventions</c>: every <c>DateTimeOffset</c> property becomes INTEGER unix-ms.</summary>
    public static ModelConfigurationBuilder UseUnixMillisecondsTimestamps(this ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        // Also applies to DateTimeOffset? properties (EF pre-convention configuration covers the nullable form).
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UnixMillisecondsDateTimeOffsetConverter>().HaveColumnType("INTEGER");
        return configurationBuilder;
    }
}
