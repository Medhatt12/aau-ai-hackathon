using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;

namespace SpacePulse.Modules.Bookings.Infrastructure;

/// <summary>
/// Conditional state transitions of design §4.1 (ARCH-DEC-ITER02-7). Each runs inside its own <c>BEGIN IMMEDIATE</c>
/// transaction with the guard <c>Status = 'Confirmed' AND GhostEvaluatedAtUtc IS NULL</c> (+ window guard). A return value of
/// <c>true</c> means exactly this writer won the transition (1 row) and must publish the event after the method returned
/// (i.e. after commit); <c>false</c> means another writer won or the guard no longer holds — nothing was changed.
/// </summary>
internal sealed class BookingTransitions(BookingsDbContext db)
{
    /// <summary><c>Confirmed → CheckedIn</c> if <paramref name="atUtc"/> lies inside the persisted window (inclusive bounds).</summary>
    public Task<bool> TryCheckInAsync(Guid bookingId, CheckInMethod method, DateTimeOffset atUtc, CancellationToken cancellationToken) =>
        InImmediateTransactionAsync(
            async () => await db.Bookings
                .Where(b => b.Id == bookingId
                    && b.Status == BookingStatus.Confirmed
                    && b.GhostEvaluatedAtUtc == null
                    && b.CheckInOpensAtUtc <= atUtc
                    && b.GraceExpiresAtUtc >= atUtc)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(b => b.Status, BookingStatus.CheckedIn)
                        .SetProperty(b => b.CheckedInAtUtc, atUtc)
                        .SetProperty(b => b.CheckInMethod, method),
                    cancellationToken) == 1,
            cancellationToken);

    /// <summary>
    /// Verified ghost: <c>Confirmed → AutoReleased</c> and deletion of <b>all</b> room and user claims in the same transaction
    /// (invariant I8, ADR-0004 amendment ITER-02-A1). Only after grace expiry (<paramref name="nowUtc"/> ≥ GraceExpiresAtUtc).
    /// </summary>
    public Task<bool> TryAutoReleaseAsync(Guid bookingId, DateTimeOffset nowUtc, double coverage, CancellationToken cancellationToken) =>
        InImmediateTransactionAsync(
            async () =>
            {
                var updated = await db.Bookings
                    .Where(b => b.Id == bookingId
                        && b.Status == BookingStatus.Confirmed
                        && b.GhostEvaluatedAtUtc == null
                        && b.GraceExpiresAtUtc <= nowUtc)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(b => b.Status, BookingStatus.AutoReleased)
                            .SetProperty(b => b.GhostClassification, GhostClassification.Verified)
                            .SetProperty(b => b.GhostEvaluatedAtUtc, nowUtc)
                            .SetProperty(b => b.GhostCoverage, coverage)
                            .SetProperty(b => b.ReleasedAtUtc, nowUtc),
                        cancellationToken);
                if (updated != 1)
                {
                    return false;
                }

                await db.RoomClaims.Where(c => c.BookingId == bookingId).ExecuteDeleteAsync(cancellationToken);
                await db.UserClaims.Where(c => c.BookingId == bookingId).ExecuteDeleteAsync(cancellationToken);
                return true;
            },
            cancellationToken);

    /// <summary>Unverified: sets the Unconfirmed flag once; the status stays <c>Confirmed</c> and the claims stay.</summary>
    public Task<bool> TryFlagUnverifiedAsync(Guid bookingId, DateTimeOffset nowUtc, double coverage, string? reasons, CancellationToken cancellationToken) =>
        InImmediateTransactionAsync(
            async () => await db.Bookings
                .Where(b => b.Id == bookingId
                    && b.Status == BookingStatus.Confirmed
                    && b.GhostEvaluatedAtUtc == null
                    && b.GraceExpiresAtUtc <= nowUtc)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(b => b.GhostClassification, GhostClassification.Unverified)
                        .SetProperty(b => b.GhostEvaluatedAtUtc, nowUtc)
                        .SetProperty(b => b.GhostCoverage, coverage)
                        .SetProperty(b => b.GhostReasons, reasons),
                    cancellationToken) == 1,
            cancellationToken);

    private async Task<bool> InImmediateTransactionAsync(Func<Task<bool>> work, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var transaction = connection.BeginTransaction(deferred: false); // BEGIN IMMEDIATE
            await db.Database.UseTransactionAsync(transaction, cancellationToken);
            try
            {
                if (!await work())
                {
                    return false; // nothing changed; disposing the transaction rolls back
                }

                await transaction.CommitAsync(cancellationToken);
                return true;
            }
            finally
            {
                await db.Database.UseTransactionAsync(null, CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
