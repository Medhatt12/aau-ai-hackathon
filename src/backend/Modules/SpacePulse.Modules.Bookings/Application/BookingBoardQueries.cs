using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// Board read rule (design §4.6, V-13): one query over active bookings (<c>Confirmed</c>/<c>CheckedIn</c>) with
/// <c>EndUtc &gt; now</c> that start before the end of the local org day. No booking id, user or title leaves this type.
/// </summary>
internal sealed class BookingBoardQueries(BookingsDbContext db, BookingCalendar calendar) : IBookingBoardQueries
{
    public async Task<IReadOnlyDictionary<string, RoomBookingNowDto>> GetNowAsync(DateTimeOffset now, CancellationToken ct)
    {
        var endOfDay = EndOfLocalDay(now, calendar.Zone);
        var bookings = await db.Bookings.AsNoTracking()
            .Where(b => (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.CheckedIn) && b.EndUtc > now && b.StartUtc < endOfDay)
            .Select(b => new { b.RoomId, b.Status, b.StartUtc, b.EndUtc, b.GhostClassification })
            .ToListAsync(ct);

        var result = new Dictionary<string, RoomBookingNowDto>(StringComparer.Ordinal);
        foreach (var room in bookings.GroupBy(b => b.RoomId, StringComparer.Ordinal))
        {
            var current = room.Where(b => b.StartUtc <= now).OrderBy(b => b.StartUtc).FirstOrDefault();
            var next = room.Where(b => b.StartUtc > now).Select(b => (DateTimeOffset?)b.StartUtc).Min();
            result[room.Key] = current is null
                ? new RoomBookingNowDto(room.Key, BoardBookingNow.Free, null, next, Unconfirmed: false)
                : new RoomBookingNowDto(
                    room.Key,
                    current.Status == BookingStatus.CheckedIn ? BoardBookingNow.CheckedIn : BoardBookingNow.Booked,
                    current.EndUtc,
                    next,
                    current.GhostClassification == GhostClassification.Unverified);
        }

        return result;
    }

    /// <summary>UTC instant of the next local midnight after <paramref name="now"/> in the org time zone.</summary>
    internal static DateTimeOffset EndOfLocalDay(DateTimeOffset now, TimeZoneInfo zone)
    {
        var localMidnight = TimeZoneInfo.ConvertTime(now, zone).Date.AddDays(1);
        while (zone.IsInvalidTime(localMidnight))
        {
            localMidnight = localMidnight.AddMinutes(30); // zones with a DST jump at midnight
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localMidnight, DateTimeKind.Unspecified), zone), TimeSpan.Zero);
    }
}

/// <summary>S1 <c>GET /settings/timers</c> (design §4.7, ARCH-DEC-ITER02-12): read-only effective timers + overrides.</summary>
internal sealed class TimerSettingsQuery(IOptions<BookingTimerOptions> timers, IOptions<OrganizationOptions> organization, IOccupancySettings occupancy)
{
    public TimersDto Get()
    {
        var t = timers.Value;
        var overrides = new List<string>();
        if (t.CheckInLeadSeconds != BookingTimerOptions.DefaultCheckInLeadSeconds)
        {
            overrides.Add("checkInLeadSeconds");
        }

        if (t.GracePeriodSeconds != BookingTimerOptions.DefaultGracePeriodSeconds)
        {
            overrides.Add("gracePeriodSeconds");
        }

        if (occupancy.StaleThresholdSeconds != occupancy.DefaultStaleThresholdSeconds)
        {
            overrides.Add("staleThresholdSeconds");
        }

        return new TimersDto(organization.Value.TimeZone, t.CheckInLeadSeconds, t.GracePeriodSeconds, occupancy.StaleThresholdSeconds, overrides);
    }
}
