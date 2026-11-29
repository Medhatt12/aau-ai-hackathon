using System.Text.Json;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.TestCalendar;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>ET-08 (feat-007-008 design §6, ARCH-DEC-ITER04-11): <see cref="IBookingReleaseQueries"/> for M-01.</summary>
public sealed class BookingReleaseQueriesTests
{
    private static readonly DateTimeOffset Today = Local(2026, 11, 28, 0);
    private static readonly DateTimeOffset AsOf = Local(2026, 11, 28, 18);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US_023_AC4_fixture_returns_todays_auto_and_early_releases_only_without_ids()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(AsOf);
        await using (var db = database.NewContext())
        {
            db.Bookings.AddRange(
                Released("orion", Local(2026, 11, 28, 10), Local(2026, 11, 28, 11), BookingStatus.AutoReleased, Local(2026, 11, 28, 10, 15)),
                Released("lyra", Local(2026, 11, 28, 13), Local(2026, 11, 28, 14), BookingStatus.AutoReleased, Local(2026, 11, 28, 13, 15)),
                Released("vega", Local(2026, 11, 28, 15), Local(2026, 11, 28, 16), BookingStatus.ReleasedEarly, Local(2026, 11, 28, 15, 15)),
                Released("nova", Local(2026, 11, 27, 10), Local(2026, 11, 27, 11), BookingStatus.AutoReleased, Local(2026, 11, 27, 10, 15)), // yesterday
                Released("cygnus", Local(2026, 11, 28, 9), Local(2026, 11, 28, 10), BookingStatus.Cancelled, null),
                Released("polaris", Local(2026, 11, 28, 9), Local(2026, 11, 28, 10), BookingStatus.Confirmed, null));
            await db.SaveChangesAsync(Ct);
        }

        await using var context = database.NewContext();
        var released = await new BookingReleaseQueries(context).GetReleasedAsync(Today, AsOf, Ct);

        Assert.Equal(["orion", "lyra", "vega"], released.Select(r => r.RoomId).ToArray());
        Assert.Equal([BookingStatus.AutoReleased, BookingStatus.AutoReleased, BookingStatus.ReleasedEarly], released.Select(r => r.Status).ToArray());
        Assert.Equal(2.25, released.Sum(r => (r.EndUtc - r.ReleasedAtUtc).TotalHours), 9);

        // No booking id, user or title leaves Bookings (BR-009).
        Assert.Equal(["RoomId", "Status", "EndUtc", "ReleasedAtUtc"], typeof(ReleasedBookingDto).GetProperties().Select(p => p.Name).ToArray());
        Assert.DoesNotContain("TITLE", JsonSerializer.Serialize(released), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Window_is_half_open()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(AsOf);
        await using (var db = database.NewContext())
        {
            db.Bookings.AddRange(
                Released("orion", Local(2026, 11, 27, 23, 45), Local(2026, 11, 28, 0, 30), BookingStatus.AutoReleased, Today),
                Released("lyra", Local(2026, 11, 28, 17), Local(2026, 11, 28, 19), BookingStatus.AutoReleased, AsOf));
            await db.SaveChangesAsync(Ct);
        }

        await using var context = database.NewContext();
        var released = await new BookingReleaseQueries(context).GetReleasedAsync(Today, AsOf, Ct);

        Assert.Equal("orion", Assert.Single(released).RoomId);
    }

    private static Booking Released(string roomId, DateTimeOffset start, DateTimeOffset end, BookingStatus status, DateTimeOffset? releasedAt) =>
        new()
        {
            Id = Guid.NewGuid(),
            RoomId = roomId,
            UserId = Guid.NewGuid(),
            Title = "TITLE-secret",
            Attendees = 2,
            StartUtc = start,
            EndUtc = end,
            Status = status,
            CreatedAtUtc = start.AddDays(-1),
            CheckInOpensAtUtc = start.AddMinutes(-10),
            GraceExpiresAtUtc = start.AddMinutes(10),
            ReleasedAtUtc = releasedAt,
        };
}
