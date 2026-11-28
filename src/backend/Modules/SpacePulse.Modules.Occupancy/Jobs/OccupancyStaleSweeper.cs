using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Occupancy.Application;

namespace SpacePulse.Modules.Occupancy.Jobs;

/// <summary>
/// Pushes stale transitions (design §3.3): every <c>StaleSweepIntervalSeconds</c> each room whose known state became
/// stale and was not yet pushed gets exactly one <c>RoomOccupancyUpdated(StateChanged: true)</c>. No DB row (staleness is
/// derived from gaps in the log). Reads apply staleness themselves, so correctness never depends on this tick.
/// </summary>
internal sealed partial class OccupancyStaleSweeper(
    RoomOccupancyStore store,
    OccupancyIngestion ingestion,
    IOptions<OccupancyOptions> options,
    TimeProvider timeProvider,
    ILogger<OccupancyStaleSweeper> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.StaleSweepIntervalSeconds), timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunOnceAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown
        }
    }

    /// <summary>One sweep (also called directly by tests).</summary>
    /// <returns>Number of transitions published (occupancy stale + noise → Unknown, ARCH-DEC-ITER03-9).</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var published = 0;
        foreach (var room in store.All)
        {
            try
            {
                if (await ingestion.PublishStaleIfDueAsync(room, cancellationToken))
                {
                    published++;
                }

                if (await ingestion.PublishNoiseUnknownIfDueAsync(room, cancellationToken))
                {
                    published++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // One room must not stop the sweep; type only (no payload).
                LogSweepFailed(logger, room.RoomId, ex.GetType().Name);
            }
        }

        return published;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Occupancy stale sweep failed for room {RoomId} ({ErrorType})")]
    private static partial void LogSweepFailed(ILogger logger, string roomId, string errorType);
}
