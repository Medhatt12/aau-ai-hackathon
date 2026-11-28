using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Bookings.Jobs;

/// <summary>
/// Ghost-booking evaluator (design §4.3, ADR-0010, ARCH-DEC-ITER02-9/21a). Runs once immediately at start (catch-up after a
/// restart, US-011-AC8), then every <c>GhostSweepIntervalSeconds</c>. A single loop ⇒ ticks never overlap. Exactly-once is
/// the conditional transition on persisted state (<see cref="BookingTransitions"/>); there is no in-memory schedule.
/// No decision is taken unless MQTT ingestion has been listening continuously for ≥ <c>GhostSettleSeconds</c> (checked at
/// the start of every tick and again before each candidate's transaction).
/// </summary>
internal sealed partial class GhostBookingEvaluator(
    IServiceScopeFactory scopeFactory,
    IIngestionStatus ingestionStatus,
    IIntegrationEventPublisher publisher,
    IOptions<GhostEvaluatorOptions> options,
    TimeProvider time,
    ILogger<GhostBookingEvaluator> logger) : BackgroundService
{
    /// <summary>Maximum candidates per tick (the rest follow on the next tick).</summary>
    public const int BatchSize = 50;

    private const string SystemPresenceActor = "system:presence";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        LogStarted(logger, settings.GhostSweepIntervalSeconds, settings.GhostSettleSeconds);
        try
        {
            await RunTickAsync(stoppingToken);
            using var timer = new PeriodicTimer(settings.SweepInterval, time);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunTickAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutdown: undecided candidates stay candidates (persisted state)
        }
    }

    /// <summary>One evaluation pass (also called directly by module tests).</summary>
    /// <returns>Number of transitions this pass won.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var settle = options.Value.Settle;
        var now = time.GetUtcNow();
        if (!IsListening(now, settle))
        {
            BookingMetrics.TicksSkippedNotListening.Add(1);
            LogSkippedNotListening(logger);
            return 0;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<BookingsDbContext>();
        var cutoff = now - settle;
        var candidates = await db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.Confirmed && b.GhostEvaluatedAtUtc == null && b.GraceExpiresAtUtc <= cutoff)
            .OrderBy(b => b.GraceExpiresAtUtc)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        var won = 0;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                switch (await EvaluateAsync(services, db, candidate, settle, cancellationToken))
                {
                    case EvaluationResult.Won:
                        won++;
                        break;
                    case EvaluationResult.NotListening:
                        return won; // ingestion stopped listening mid-tick: no further decisions this tick
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // SR-REL-01: an exception ⇒ no release; the booking stays a candidate. Id + exception type only.
                LogEvaluationFailed(logger, candidate.Id, ex.GetType().Name);
            }
        }

        return won;
    }

    private async Task RunTickAsync(CancellationToken stoppingToken)
    {
        try
        {
            await RunOnceAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            // e.g. database busy beyond the timeout: next tick retries (state is persisted).
            LogTickFailed(logger, ex.GetType().Name);
        }
    }

    private async Task<EvaluationResult> EvaluateAsync(
        IServiceProvider services, BookingsDbContext db, Booking candidate, TimeSpan settle, CancellationToken cancellationToken)
    {
        // 1. Evidence from the persisted log, outside the transaction (read-only, WAL).
        var history = services.GetRequiredService<IOccupancyHistory>();
        var summary = await history.GetWindowSummaryAsync(candidate.RoomId, candidate.CheckInOpensAtUtc, candidate.GraceExpiresAtUtc, cancellationToken);

        // 2. Pure, fail-safe classification.
        var decision = GhostClassifier.Classify(summary);

        // Listening guard again immediately before the transaction (ARCH-DEC-ITER02-21a).
        var now = time.GetUtcNow();
        if (!IsListening(now, settle))
        {
            BookingMetrics.TicksSkippedNotListening.Add(1);
            LogSkippedNotListening(logger);
            return EvaluationResult.NotListening;
        }

        // 3. Conditional transition (BEGIN IMMEDIATE; guard Status='Confirmed' AND GhostEvaluatedAtUtc IS NULL).
        var transitions = services.GetRequiredService<BookingTransitions>();
        var (won, reason) = decision.Kind switch
        {
            GhostDecisionKind.PresenceCheckIn => (
                await transitions.TryCheckInAsync(candidate.Id, CheckInMethod.Presence, decision.CheckedInAtUtc!.Value, cancellationToken),
                BookingChangeReason.CheckedIn),
            GhostDecisionKind.Verified => (
                await transitions.TryAutoReleaseAsync(candidate.Id, now, decision.Coverage, cancellationToken),
                BookingChangeReason.AutoReleased),
            _ => (
                await transitions.TryFlagUnverifiedAsync(candidate.Id, now, decision.Coverage, decision.ReasonList, cancellationToken),
                BookingChangeReason.Unconfirmed),
        };
        if (!won)
        {
            return EvaluationResult.Lost; // another writer (B5, presence, an earlier tick, a second loop) won: nothing to do
        }

        // 4. Committed: audit log, metrics, exactly one event.
        var current = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == candidate.Id, CancellationToken.None);
        var outcome = reason.ToString();
        BookingMetrics.GhostEvaluations.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
        if (reason == BookingChangeReason.CheckedIn)
        {
            LogPresenceCheckIn(logger, current.Id, current.RoomId, SystemPresenceActor, nameof(CheckInMethod.Presence));
        }
        else
        {
            var delay = now - candidate.GraceExpiresAtUtc;
            if (reason == BookingChangeReason.AutoReleased)
            {
                BookingMetrics.AutoReleaseDelay.Record(delay.TotalSeconds);
            }

            LogDecided(
                logger,
                current.Id,
                current.RoomId,
                outcome,
                candidate.CheckInOpensAtUtc,
                candidate.GraceExpiresAtUtc,
                decision.Coverage,
                decision.ReasonList ?? "-",
                (long)delay.TotalMilliseconds);
        }

        await publisher.PublishAsync(
            new BookingChanged(current.Id, current.RoomId, current.UserId, reason, BookingPolicy.Map(current, now), now),
            cancellationToken);
        return EvaluationResult.Won;
    }

    private bool IsListening(DateTimeOffset now, TimeSpan settle) =>
        ingestionStatus.ListeningSinceUtc is { } since && now - since >= settle;

    private enum EvaluationResult
    {
        Won,
        Lost,
        NotListening,
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Ghost evaluator started: interval {IntervalSeconds} s, settle {SettleSeconds} s")]
    private static partial void LogStarted(ILogger logger, int intervalSeconds, int settleSeconds);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ghost evaluation skipped: MQTT ingestion not listening long enough")]
    private static partial void LogSkippedNotListening(ILogger logger);

    /// <summary>SR-REL-06 outcome audit line: IDs, codes, window, coverage, decision delay — no names/titles/payloads.</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} room {RoomId} → {Outcome} actor=system window={WindowStartUtc:O}..{WindowEndUtc:O} coverage={Coverage:F3} reasons={Reasons} delayMs={DelayMs}")]
    private static partial void LogDecided(
        ILogger logger, Guid bookingId, string roomId, string outcome, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, double coverage, string reasons, long delayMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} in room {RoomId} checked in by {Actor} method={Method} (evaluator catch-up)")]
    private static partial void LogPresenceCheckIn(ILogger logger, Guid bookingId, string roomId, string actor, string method);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ghost evaluation of booking {BookingId} failed ({ErrorType}); kept as candidate")]
    private static partial void LogEvaluationFailed(ILogger logger, Guid bookingId, string errorType);

    [LoggerMessage(Level = LogLevel.Error, Message = "Ghost evaluator tick failed ({ErrorType})")]
    private static partial void LogTickFailed(ILogger logger, string errorType);
}
