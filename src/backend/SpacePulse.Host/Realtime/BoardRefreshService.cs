namespace SpacePulse.Host.Realtime;

/// <summary>
/// ARCH-DEC-ITER02-15: pushes every room once at startup and at every 15-min boundary + 1 s (bookings start/end on
/// slot boundaries; releases have their own event), so <c>Booked → Free</c> at booking end and <c>nextStartUtc</c>
/// stay correct without events. Clients that miss a push resync via R4 (G4).
/// </summary>
internal sealed partial class BoardRefreshService(RoomStatusBroadcaster broadcaster, TimeProvider time, ILogger<BoardRefreshService> logger) : BackgroundService
{
    private static readonly TimeSpan Slot = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AfterBoundary = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RefreshAsync(stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(DelayUntilNextRefresh(time.GetUtcNow()), time, stoppingToken);
                await RefreshAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown
        }
    }

    /// <summary>Time until the next "15-min boundary + 1 s" instant (UTC; org offsets are whole quarter hours), in (0, 15 min].</summary>
    internal static TimeSpan DelayUntilNextRefresh(DateTimeOffset now)
    {
        var slotTicks = Slot.Ticks;
        var shifted = now.UtcTicks - AfterBoundary.Ticks;
        var next = new DateTimeOffset((((shifted / slotTicks) + 1) * slotTicks) + AfterBoundary.Ticks, TimeSpan.Zero);
        var delay = next - now;
        return delay < TimeSpan.FromMilliseconds(100) ? TimeSpan.FromMilliseconds(100) : delay;
    }

    private async Task RefreshAsync(CancellationToken stoppingToken)
    {
        try
        {
            await broadcaster.PushAllAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            LogRefreshFailed(logger, ex.GetType().Name); // next boundary retries; clients resync via R4
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Board refresh failed ({ErrorType})")]
    private static partial void LogRefreshFailed(ILogger logger, string errorType);
}
