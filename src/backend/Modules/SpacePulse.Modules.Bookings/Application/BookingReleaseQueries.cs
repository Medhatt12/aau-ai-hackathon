using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Infrastructure;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// <see cref="IBookingReleaseQueries"/> (feat-007-008 design §6, ARCH-DEC-ITER04-11): read-only projection of released
/// bookings; no booking id, user or title leaves this type.
/// </summary>
internal sealed class BookingReleaseQueries(BookingsDbContext db) : IBookingReleaseQueries
{
    public async Task<IReadOnlyList<ReleasedBookingDto>> GetReleasedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var rows = await db.Bookings.AsNoTracking()
            .Where(b => (b.Status == BookingStatus.AutoReleased || b.Status == BookingStatus.ReleasedEarly)
                && b.ReleasedAtUtc != null && b.ReleasedAtUtc >= fromUtc && b.ReleasedAtUtc < toUtc)
            .Select(b => new { b.RoomId, b.Status, b.EndUtc, b.ReleasedAtUtc })
            .ToListAsync(ct);

        return rows
            .Select(r => new ReleasedBookingDto(r.RoomId, r.Status, r.EndUtc, r.ReleasedAtUtc!.Value))
            .OrderBy(r => r.ReleasedAtUtc)
            .ThenBy(r => r.RoomId, StringComparer.Ordinal)
            .ToList();
    }
}
