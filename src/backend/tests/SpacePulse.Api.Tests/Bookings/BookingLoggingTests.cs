using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>SR-BKG-16 / SEC-REQ-21: booking flows log ids and codes only — never titles, reasons, names or e-mails (all levels incl. Debug).</summary>
public sealed class BookingLoggingTests
{
    private const string TitleMarker = "TITLE-MARKER-7f3a";
    private const string ReasonMarker = "REASON-MARKER-91c2";

    [Fact]
    public async Task BookingFlow_LogsContainNoTitleReasonOrNames()
    {
        using var factory = new SpacePulseApiFactory
        {
            Time = new TestClock(Now),
            Settings = new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Default"] = "Debug",
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Debug",
                ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Debug",
            },
        };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);

        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11), title: TitleMarker);
        using (var invalid = await emma.CreateBookingAsync("orion", Local(D, 12), Local(D, 13), title: TitleMarker + "\u0000"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using (var conflict = await ben.CreateBookingAsync("orion", Local(D, 10), Local(D, 11), title: TitleMarker))
        {
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        }

        using (var schedule = await felix.ScheduleAsync("orion", Local(D, 0), Local(D, 23)))
        {
            Assert.Equal(HttpStatusCode.OK, schedule.StatusCode);
        }

        using (var cancel = await felix.CancelBookingAsync(booking.Id(), ReasonMarker))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        var logs = string.Join('\n', factory.Logs.Entries);
        Assert.Contains(booking.Id(), logs, StringComparison.OrdinalIgnoreCase); // ids are what gets logged
        Assert.Contains("Debug", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(TitleMarker, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(ReasonMarker, logs, StringComparison.Ordinal);
        foreach (var user in new[] { SpacePulseApiFactory.Emma, SpacePulseApiFactory.Ben, SpacePulseApiFactory.Felix })
        {
            Assert.DoesNotContain(user.Email, logs, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(user.DisplayName, logs, StringComparison.Ordinal);
            Assert.DoesNotContain(user.Password, logs, StringComparison.Ordinal);
        }
    }
}
