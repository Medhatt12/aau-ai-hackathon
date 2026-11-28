using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// Live presence check-in (design §4.4, US-011-AC2, ARCH-DEC-ITER02-10). Runs inside the room's ingestion gate, so it is
/// short: one indexed query (usually 0 rows ⇒ no transaction) and one conditional update per hit. Never throws.
/// <c>t</c> = backend receipt time of the Occupied message (BR-011).
/// </summary>
internal sealed partial class PresenceCheckInHandler(
    BookingsDbContext db,
    BookingTransitions transitions,
    IIntegrationEventPublisher publisher,
    TimeProvider time,
    ILogger<PresenceCheckInHandler> logger) : IIntegrationEventHandler<RoomOccupancyUpdated>
{
    private const string SystemPresenceActor = "system:presence";

    public async Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var occupancy = integrationEvent.Occupancy;
        if (occupancy.State != OccupancyState.Occupied || occupancy.ReceivedAtUtc is not { } receivedAt)
        {
            return;
        }

        try
        {
            var roomId = occupancy.RoomId;
            var hits = await FindWindowHitsAsync(db, roomId, receivedAt, cancellationToken);

            foreach (var hit in hits)
            {
                if (hit.GhostEvaluatedAtUtc is not null)
                {
                    // Residual race (risk R2): presence inside the window of an already evaluated booking. Must stay 0.
                    BookingMetrics.PresenceAfterEvaluation.Add(1);
                    LogPresenceAfterEvaluation(logger, hit.Id, roomId);
                    continue;
                }

                if (!await transitions.TryCheckInAsync(hit.Id, CheckInMethod.Presence, receivedAt, cancellationToken))
                {
                    continue; // another writer won (B5, evaluator, a concurrent presence event)
                }

                var current = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == hit.Id, CancellationToken.None);
                var now = time.GetUtcNow();
                LogCheckedIn(logger, current.Id, current.RoomId, SystemPresenceActor, nameof(CheckInMethod.Presence));
                await publisher.PublishAsync(
                    new BookingChanged(current.Id, current.RoomId, current.UserId, BookingChangeReason.CheckedIn, BookingPolicy.Map(current, now), now),
                    CancellationToken.None);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Never throw into the ingestion path; the evaluator's catch-up recomputes presence from the persisted log (D7).
            LogFailed(logger, occupancy.RoomId, ex.GetType().Name);
        }
    }

    /// <summary>Bookings of the room whose check-in window contains <paramref name="receivedAt"/>: still checkable, or already evaluated (R2 metric).</summary>
    internal static Task<List<WindowHit>> FindWindowHitsAsync(BookingsDbContext db, string roomId, DateTimeOffset receivedAt, CancellationToken cancellationToken) =>
        db.Bookings.AsNoTracking()
            .Where(b => b.RoomId == roomId
                && b.CheckInOpensAtUtc <= receivedAt
                && b.GraceExpiresAtUtc >= receivedAt
                && (b.Status == BookingStatus.Confirmed || b.GhostEvaluatedAtUtc != null))
            .Select(b => new WindowHit(b.Id, b.GhostEvaluatedAtUtc))
            .ToListAsync(cancellationToken);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} in room {RoomId} checked in by {Actor} method={Method}")]
    private static partial void LogCheckedIn(ILogger logger, Guid bookingId, string roomId, string actor, string method);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Presence received inside the window of already evaluated booking {BookingId} in room {RoomId}")]
    private static partial void LogPresenceAfterEvaluation(ILogger logger, Guid bookingId, string roomId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Presence check-in for room {RoomId} failed ({ErrorType})")]
    private static partial void LogFailed(ILogger logger, string roomId, string errorType);
}

/// <summary>Projection of <see cref="PresenceCheckInHandler.FindWindowHitsAsync"/>.</summary>
internal sealed record WindowHit(Guid Id, DateTimeOffset? GhostEvaluatedAtUtc);
