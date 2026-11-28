using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using SpacePulse.Modules.Occupancy.Infrastructure;

namespace SpacePulse.Modules.Occupancy.Application;

/// <summary>
/// <see cref="IOccupancyHistory"/> (design §3.4): one query over the room's evidence rows, then the pure
/// <see cref="OccupancyWindowCalculator"/>.
/// </summary>
internal sealed class OccupancyHistory(OccupancyDbContext db, RoomOccupancyStore store, OccupancySettings settings, TimeProvider timeProvider) : IOccupancyHistory
{
    public async Task<OccupancyWindowSummary> GetWindowSummaryAsync(string roomId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        if (store.Find(roomId) is null)
        {
            return new OccupancyWindowSummary(roomId, fromUtc, toUtc, HasSensor: false, 0, false, null, OccupancyState.Unknown, []);
        }

        var stale = settings.StaleThreshold;
        var lowerBound = fromUtc - stale;
        var evaluatedAt = timeProvider.GetUtcNow();
        var upperBound = evaluatedAt > toUtc ? evaluatedAt : toUtc;

        // Rows received in [from − stale, evaluation time] (rows after `to` are used only for LateOccupied) ...
        var rows = await db.Events.AsNoTracking()
            .Where(e => e.RoomId == roomId && e.ReceivedAtUtc >= lowerBound && e.ReceivedAtUtc <= upperBound)
            .OrderBy(e => e.ReceivedAtUtc).ThenBy(e => e.Id)
            .ToListAsync(ct);

        // ... plus the last row before that range (any age) so a boot change at the window start is detected.
        var before = await db.Events.AsNoTracking()
            .Where(e => e.RoomId == roomId && e.ReceivedAtUtc < lowerBound)
            .OrderByDescending(e => e.ReceivedAtUtc).ThenByDescending(e => e.Id)
            .FirstOrDefaultAsync(ct);
        if (before is not null)
        {
            rows.Insert(0, before);
        }

        var result = OccupancyWindowCalculator.Calculate(rows, fromUtc, toUtc, stale);
        return new OccupancyWindowSummary(
            roomId,
            fromUtc,
            toUtc,
            HasSensor: true,
            result.KnownCoverage,
            result.EverOccupied,
            result.FirstOccupiedReceivedAtUtc,
            result.StateAtEnd,
            result.QualityFlags);
    }
}

/// <summary>Applies Occupancy migrations at startup (module order 40). Current state is not restored from the DB.</summary>
internal sealed partial class OccupancyInitializer(OccupancyDbContext db, OccupancySettings settings, ILogger<OccupancyInitializer> logger) : IModuleInitializer
{
    public int Order => ModuleOrder.Occupancy;

    public string ModuleName => "Occupancy";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        LogReady(logger, settings.StaleThresholdSeconds);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Occupancy ready: stale threshold {StaleThresholdSeconds} s")]
    private static partial void LogReady(ILogger logger, int staleThresholdSeconds);
}
