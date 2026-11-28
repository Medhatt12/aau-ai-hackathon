using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>US-004-AC8 / BT-05 (booking survives a backend restart) and OBS-05 (Data Protection keys persisted, ADR-0007 revision 2026-11-28).</summary>
public sealed class BookingRestartTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US004_AC8_confirmed_booking_is_still_present_and_blocking_after_restart()
    {
        var path = SpacePulseApiFactory.NewTempDatabasePath();
        try
        {
            string bookingId;
            using (var first = new SpacePulseApiFactory { Time = new TestClock(Now), DatabasePath = path, KeepDatabase = true })
            {
                using var emma = await first.SignInAsync(SpacePulseApiFactory.Emma);
                bookingId = (await emma.BookAsync("orion", Local(D, 10), Local(D, 11), title: "Survives restart")).Id();
            }

            using var second = new SpacePulseApiFactory { Time = new TestClock(Now), DatabasePath = path };
            using var emmaAgain = await second.SignInAsync(SpacePulseApiFactory.Emma);
            using var ben = await second.SignInAsync(SpacePulseApiFactory.Ben);

            var mine = Assert.Single(await emmaAgain.MineAsync());
            Assert.Equal(bookingId, mine.Id());
            Assert.Equal("Confirmed", mine.GetProperty("status").GetString());
            using var conflict = await ben.CreateBookingAsync("orion", Local(D, 10), Local(D, 11));
            await conflict.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
            Assert.DoesNotContain("orion", await ben.AvailableRoomIdsAsync(Local(D, 10), Local(D, 11), 1));
        }
        finally
        {
            SpacePulseApiFactory.DeleteDatabase(path);
        }
    }

    [Fact]
    public async Task OBS05_session_cookie_survives_host_recreation_when_keys_path_is_configured()
    {
        var path = SpacePulseApiFactory.NewTempDatabasePath();
        var keys = Path.Combine(Path.GetTempPath(), $"spacepulse-dp-{Guid.NewGuid():N}");
        var settings = new Dictionary<string, string?> { ["SpacePulse:DataProtection:KeysPath"] = keys };
        try
        {
            string cookie;
            using (var first = new SpacePulseApiFactory { DatabasePath = path, KeepDatabase = true, Settings = settings })
            {
                using var client = first.CreateApiClient(handleCookies: false);
                using var login = await client.LoginAsync(SpacePulseApiFactory.Emma);
                Assert.Equal(HttpStatusCode.OK, login.StatusCode);
                cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
            }

            Assert.NotEmpty(Directory.GetFiles(keys, "key-*.xml"));
            using var second = new SpacePulseApiFactory { DatabasePath = path, Settings = settings };
            using var again = second.CreateApiClient(handleCookies: false);
            using var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
            me.Headers.Add("Cookie", cookie);

            using var response = await again.SendAsync(me, Ct);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            SpacePulseApiFactory.DeleteDatabase(path);
            try
            {
                Directory.Delete(keys, recursive: true);
            }
            catch (IOException)
            {
                // best effort temp cleanup
            }
        }
    }
}
