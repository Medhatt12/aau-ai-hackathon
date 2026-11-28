using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Identity.Contracts;
using SpacePulse.Modules.Rooms.Contracts;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>R3 item for callers who are neither booker nor FacilityManager: a separate type without identifying data (BR-009, SR-BKG-06).</summary>
internal sealed record PublicScheduleItem(DateTimeOffset StartUtc, DateTimeOffset EndUtc, BookingStatus Status, bool IsOwn);

/// <summary>Read use cases R2, R3, B2, B3 (feat-002 design §5, §7, §8). <c>now</c> is read once per request.</summary>
internal sealed class BookingQueries(
    BookingsDbContext db,
    IRoomQueries rooms,
    IUserDirectory users,
    BookingPolicy policy,
    TimeProvider time)
{
    public static readonly TimeSpan MaxScheduleWindow = TimeSpan.FromDays(7);
    /// <summary>B2 window cap: 31 × 24 h (rest-api-v1 B2, ARCH-DEC-ITER01-11; SR-BKG-12).</summary>
    public static readonly TimeSpan MaxMineWindow = TimeSpan.FromDays(31);
    public static readonly TimeSpan MineDefaultPast = TimeSpan.FromDays(7);
    public static readonly TimeSpan MineDefaultFuture = TimeSpan.FromDays(15);

    /// <summary>R2: rooms with capacity ≥ attendees and no claimed slot in [start, end); two queries, no N+1 (design §8).</summary>
    public async Task<Outcome<IReadOnlyList<RoomDto>>> GetAvailabilityAsync(string? startUtc, string? endUtc, string? attendees, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var start = RequestInput.ParseUtcField(startUtc, "startUtc", errors);
        var end = RequestInput.ParseUtcField(endUtc, "endUtc", errors);
        if (!RequestInput.TryParsePositiveInt(attendees, out var attendeeCount))
        {
            errors["attendees"] = [attendees is null ? RequestInput.RequiredMessage : "Must be a whole number of at least 1"];
        }

        if (errors.Count > 0)
        {
            return BookingProblems.Validation(errors);
        }

        if (policy.CheckSlot(start, end, now) is { } slotError)
        {
            return slotError;
        }

        var catalog = await rooms.ListAsync(cancellationToken);
        var claimed = await db.RoomClaims.AsNoTracking()
            .Where(c => c.SlotStartUtc >= start && c.SlotStartUtc < end)
            .Select(c => c.RoomId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var claimedSet = claimed.ToHashSet(StringComparer.Ordinal);

        return catalog
            .Where(r => r.Capacity >= attendeeCount && !claimedSet.Contains(r.RoomId))
            .OrderBy(r => r.Name, StringComparer.Ordinal)
            .Select(r => new RoomDto(r.RoomId, r.Name, r.Capacity, r.Equipment))
            .ToList();
    }

    /// <summary>R3: active bookings of a room intersecting [from, to), visibility-filtered per item (BR-009).</summary>
    public async Task<Outcome<IReadOnlyList<object>>> GetScheduleAsync(BookingCaller caller, string roomId, string? fromUtc, string? toUtc, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var from = RequestInput.ParseUtcField(fromUtc, "fromUtc", errors);
        var to = RequestInput.ParseUtcField(toUtc, "toUtc", errors);
        if (errors.Count == 0)
        {
            if (to <= from)
            {
                errors["toUtc"] = ["Must be after fromUtc"];
            }
            else if (to - from > MaxScheduleWindow)
            {
                errors["toUtc"] = ["The window must not exceed 7 days"];
            }
        }

        if (errors.Count > 0)
        {
            return BookingProblems.Validation(errors);
        }

        if (await rooms.FindAsync(roomId, cancellationToken) is null)
        {
            return BookingProblems.RoomNotFound();
        }

        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => b.RoomId == roomId
                && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn)
                && b.StartUtc < to && b.EndUtc > from)
            .OrderBy(b => b.StartUtc)
            .ToListAsync(cancellationToken);

        var detailed = bookings.Where(caller.MaySeeDetailsOf).Select(b => b.UserId).Distinct().ToList();
        var names = detailed.Count > 0
            ? await users.GetDisplayNamesAsync(detailed, cancellationToken)
            : new Dictionary<Guid, string>();

        return bookings.Select(b => ToScheduleItem(b, caller, names, now)).ToList();
    }

    /// <summary>B2: the caller's own bookings of every status (every role; SR-BKG-05), by start then creation.</summary>
    public async Task<Outcome<IReadOnlyList<BookingDto>>> GetMineAsync(BookingCaller caller, string? fromUtc, string? toUtc, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var from = fromUtc is null ? now - MineDefaultPast : RequestInput.ParseUtcField(fromUtc, "fromUtc", errors);
        var to = toUtc is null ? now + MineDefaultFuture : RequestInput.ParseUtcField(toUtc, "toUtc", errors);
        if (errors.Count == 0)
        {
            if (to <= from)
            {
                errors["toUtc"] = ["Must be after fromUtc"];
            }
            else if (to - from > MaxMineWindow)
            {
                errors["toUtc"] = ["The window must not exceed 31 days"];
            }
        }

        if (errors.Count > 0)
        {
            return BookingProblems.Validation(errors);
        }

        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => b.UserId == caller.UserId && b.StartUtc < to && b.EndUtc > from)
            .OrderBy(b => b.StartUtc)
            .ThenBy(b => b.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return bookings.Select(b => BookingPolicy.Map(b, now)).ToList();
    }

    /// <summary>
    /// B3: one lookup by id, authorization decided in memory. An Employee asking for another user's booking gets the
    /// same 404 as for an unknown id (BR-009, SR-BKG-02, SR-BKG-08).
    /// </summary>
    public async Task<Outcome<BookingDto>> GetAsync(BookingCaller caller, string id, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (!Guid.TryParse(id, out var bookingId))
        {
            return BookingProblems.BookingNotFound();
        }

        var booking = await db.Bookings.AsNoTracking().SingleOrDefaultAsync(b => b.Id == bookingId, cancellationToken);
        if (booking is null || !caller.MaySeeDetailsOf(booking))
        {
            return BookingProblems.BookingNotFound();
        }

        return BookingPolicy.Map(booking, now);
    }

    private static object ToScheduleItem(Booking booking, BookingCaller caller, IReadOnlyDictionary<Guid, string> names, DateTimeOffset now)
    {
        var status = BookingRules.DeriveStatus(booking.Status, booking.EndUtc, now);
        var isOwn = booking.UserId == caller.UserId;
        if (!caller.MaySeeDetailsOf(booking))
        {
            return new PublicScheduleItem(booking.StartUtc, booking.EndUtc, status, IsOwn: false);
        }

        return new ScheduleItemDto(
            booking.Id,
            booking.StartUtc,
            booking.EndUtc,
            status,
            booking.Title,
            names.TryGetValue(booking.UserId, out var name) ? name : null,
            isOwn);
    }
}
