using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks;
using SpacePulse.BuildingBlocks.Http;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Rooms.Contracts;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// Write use cases B1 (create) and B4 (cancel). Both run their authoritative checks and writes inside one
/// <c>BEGIN IMMEDIATE</c> transaction (ADR-0004 amendment, feat-002 design §2): the SQLite write lock is taken up
/// front, so the conflict/overlap/limit reads are race-free; the claim primary keys remain the integrity backstop.
/// Logs carry ids, role and problem codes only — never title, reason or names (SR-BKG-16).
/// </summary>
internal sealed partial class BookingCommands(
    BookingsDbContext db,
    IRoomQueries rooms,
    BookingPolicy policy,
    TimeProvider time,
    ILogger<BookingCommands> logger)
{
    /// <summary>B1 — validation order of feat-002 design §4 (first failing step wins).</summary>
    public async Task<Outcome<BookingDto>> CreateAsync(BookingCaller caller, CreateBookingRequest? request, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        // Step 1: field validation (all field errors in one problem).
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (request is null)
        {
            errors["body"] = ["A JSON object is required"];
            return BookingProblems.Validation(errors);
        }

        if (string.IsNullOrWhiteSpace(request.RoomId))
        {
            errors["roomId"] = [RequestInput.RequiredMessage];
        }

        var start = RequestInput.ParseUtcField(request.StartUtc, "startUtc", errors);
        var end = RequestInput.ParseUtcField(request.EndUtc, "endUtc", errors);
        var attendees = request.Attendees ?? 0;
        if (attendees < 1)
        {
            errors["attendees"] = [request.Attendees is null ? RequestInput.RequiredMessage : "Must be at least 1"];
        }

        var title = RequestInput.NormalizeText(request.Title, "title", BookingRules.TitleMaxLength, errors);
        if (errors.Count > 0)
        {
            LogRejected(logger, caller.UserId, ProblemCodes.ValidationFailed);
            return BookingProblems.Validation(errors);
        }

        // Steps 1b–6: slot rules.
        if (policy.CheckSlot(start, end, now) is { } slotError)
        {
            LogRejected(logger, caller.UserId, slotError.Code);
            return slotError;
        }

        // Steps 7–8: room lookup (static seed data, outside the transaction).
        var roomId = request.RoomId!;
        var room = await rooms.FindAsync(roomId, cancellationToken);
        if (room is null)
        {
            LogRejected(logger, caller.UserId, ProblemCodes.ResourceNotFound);
            return BookingProblems.RoomNotFound();
        }

        if (attendees > room.Capacity)
        {
            LogRejected(logger, caller.UserId, BookingProblems.CapacityExceeded);
            return BookingProblems.CapacityExceededError(room.Capacity);
        }

        var booking = new Booking
        {
            Id = Guid.NewGuid(), // SR-BKG-08: random UUIDv4, server-generated
            OrganizationId = Organization.DefaultId,
            RoomId = room.RoomId,
            UserId = caller.UserId,
            Title = title,
            Attendees = attendees,
            StartUtc = start,
            EndUtc = end,
            Status = BookingStatus.Confirmed,
            CreatedAtUtc = now,
        };

        // Steps 9–11 + insert inside BEGIN IMMEDIATE.
        var conflict = await InsertWithClaimsAsync(booking, now, cancellationToken);
        if (conflict is not null)
        {
            LogCreateConflict(logger, room.RoomId, caller.UserId, conflict.Code);
            return conflict;
        }

        LogCreated(logger, booking.Id, booking.RoomId, caller.UserId);
        return policy.ToDto(booking, now);
    }

    /// <summary>B4 — validation order of feat-002 design §4 (authorization before reason and state rules, SR-BKG-03).</summary>
    public async Task<Outcome<BookingDto>> CancelAsync(BookingCaller caller, string id, CancelBookingRequest? request, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        // Step 1: body validation.
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var reason = RequestInput.NormalizeText(request?.Reason, "reason", BookingRules.CancelReasonMaxLength, errors);
        if (errors.Count > 0)
        {
            return BookingProblems.Validation(errors);
        }

        // Step 2: one lookup by id.
        if (!Guid.TryParse(id, out var bookingId))
        {
            return BookingProblems.BookingNotFound();
        }

        var booking = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken);
        if (booking is null)
        {
            return BookingProblems.BookingNotFound();
        }

        // Steps 3–8.
        var decision = DecideCancel(booking, caller, reason, now);
        if (decision.Error is { } rejected)
        {
            LogCancelRejected(logger, booking.Id, caller.UserId, caller.Role, rejected.Code);
            return rejected;
        }

        if (decision.Unchanged)
        {
            return policy.ToDto(booking, now);
        }

        // Step 9: conditional update + claim release in one IMMEDIATE transaction.
        var onBehalf = booking.UserId != caller.UserId;
        var outcome = await CancelInTransactionAsync(booking.Id, caller, reason, now, cancellationToken);
        if (outcome.Error is { } raced)
        {
            LogCancelRejected(logger, booking.Id, caller.UserId, caller.Role, raced.Code);
            return raced;
        }

        if (outcome.Cancelled)
        {
            LogCancelled(logger, booking.Id, booking.RoomId, caller.UserId, caller.Role, onBehalf);
        }

        var current = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == booking.Id, cancellationToken);
        return policy.ToDto(current, now);
    }

    /// <summary>Steps 3–8 of the B4 order on a loaded booking.</summary>
    internal static (BookingError? Error, bool Unchanged) DecideCancel(Booking booking, BookingCaller caller, string? reason, DateTimeOffset now)
    {
        var isOwner = booking.UserId == caller.UserId;
        if (!isOwner && !caller.IsFacilityManager)
        {
            return (BookingProblems.Forbidden(), false);
        }

        if (!isOwner && reason is null)
        {
            return (BookingProblems.CancelReasonRequiredError(), false);
        }

        if (booking.Status == BookingStatus.Cancelled)
        {
            return booking.CancelledByUserId == caller.UserId ? (null, true) : (BookingProblems.AlreadyCancelled(), false);
        }

        if (now >= booking.StartUtc)
        {
            return (BookingProblems.AlreadyStarted(), false);
        }

        if (booking.Status != BookingStatus.Confirmed)
        {
            return (BookingProblems.NoLongerCancellable(), false);
        }

        return (null, false);
    }

    private async Task<BookingError?> InsertWithClaimsAsync(Booking booking, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var slots = BookingRules.Slots(booking.StartUtc, booking.EndUtc);
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var transaction = connection.BeginTransaction(deferred: false); // BEGIN IMMEDIATE
            await db.Database.UseTransactionAsync(transaction, cancellationToken);
            try
            {
                var start = booking.StartUtc;
                var end = booking.EndUtc;
                if (await db.RoomClaims.AnyAsync(c => c.RoomId == booking.RoomId && c.SlotStartUtc >= start && c.SlotStartUtc < end, cancellationToken))
                {
                    return BookingProblems.RoomConflictError();
                }

                if (await db.UserClaims.AnyAsync(c => c.UserId == booking.UserId && c.SlotStartUtc >= start && c.SlotStartUtc < end, cancellationToken))
                {
                    return BookingProblems.UserOverlapError();
                }

                var active = await db.Bookings.CountAsync(
                    b => b.UserId == booking.UserId
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn)
                        && b.EndUtc > now,
                    cancellationToken);
                if (active >= BookingRules.MaxActiveBookingsPerUser)
                {
                    return BookingProblems.LimitReachedError();
                }

                db.Bookings.Add(booking);
                db.RoomClaims.AddRange(slots.Select(s => new RoomSlotClaim { RoomId = booking.RoomId, SlotStartUtc = s, BookingId = booking.Id }));
                db.UserClaims.AddRange(slots.Select(s => new UserSlotClaim { UserId = booking.UserId, SlotStartUtc = s, BookingId = booking.Id }));
                try
                {
                    await db.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException exception) when (SlotClaimConflict.TryMap(exception, out var kind))
                {
                    // Backstop only (the pre-checks above hold the write lock): never a 500 for a claim collision.
                    db.ChangeTracker.Clear();
                    return kind == SlotClaimConflictKind.Room ? BookingProblems.RoomConflictError() : BookingProblems.UserOverlapError();
                }

                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            finally
            {
                // Uncommitted work is rolled back when the transaction is disposed. Entities are detached so a reused
                // context never holds stale claims (claims are later removed by set-based deletes).
                db.ChangeTracker.Clear();
                await db.Database.UseTransactionAsync(null, CancellationToken.None);
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<(BookingError? Error, bool Cancelled)> CancelInTransactionAsync(
        Guid bookingId, BookingCaller caller, string? reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var transaction = connection.BeginTransaction(deferred: false); // BEGIN IMMEDIATE
            await db.Database.UseTransactionAsync(transaction, cancellationToken);
            try
            {
                var updated = await db.Bookings
                    .Where(b => b.Id == bookingId && b.Status == BookingStatus.Confirmed && b.StartUtc > now)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(b => b.Status, BookingStatus.Cancelled)
                            .SetProperty(b => b.CancelledAtUtc, now)
                            .SetProperty(b => b.CancelledByUserId, caller.UserId)
                            .SetProperty(b => b.CancelledByRole, caller.Role)
                            .SetProperty(b => b.CancelReason, reason),
                        cancellationToken);
                if (updated == 0)
                {
                    // Changed concurrently since the pre-check: answer steps 5–8 from the current row.
                    var current = await db.Bookings.AsNoTracking().SingleAsync(b => b.Id == bookingId, cancellationToken);
                    var decision = DecideCancel(current, caller, reason, now);
                    return (decision.Error ?? (decision.Unchanged ? null : BookingProblems.NoLongerCancellable()), false);
                }

                // Invariant I8: claims exist iff active — release both claim sets in the same transaction.
                await db.RoomClaims.Where(c => c.BookingId == bookingId).ExecuteDeleteAsync(cancellationToken);
                await db.UserClaims.Where(c => c.BookingId == bookingId).ExecuteDeleteAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (null, true);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} created in room {RoomId} by user {UserId}")]
    private static partial void LogCreated(ILogger logger, Guid bookingId, string roomId, Guid userId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking create in room {RoomId} by user {UserId} rejected: {ProblemCode}")]
    private static partial void LogCreateConflict(ILogger logger, string roomId, Guid userId, string problemCode);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Booking create by user {UserId} rejected: {ProblemCode}")]
    private static partial void LogRejected(ILogger logger, Guid userId, string problemCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Booking {BookingId} in room {RoomId} cancelled by user {UserId} ({Role}, onBehalf={OnBehalf})")]
    private static partial void LogCancelled(ILogger logger, Guid bookingId, string roomId, Guid userId, string role, bool onBehalf);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cancel of booking {BookingId} by user {UserId} ({Role}) rejected: {ProblemCode}")]
    private static partial void LogCancelRejected(ILogger logger, Guid bookingId, Guid userId, string role, string problemCode);
}
