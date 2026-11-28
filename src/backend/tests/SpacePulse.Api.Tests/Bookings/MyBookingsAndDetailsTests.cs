using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>B2/B3 — US-006-AC1 (V-08: Confirmed/Cancelled/Completed), SR-BKG-02/05/08/12.</summary>
public sealed class MyBookingsAndDetailsTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private SpacePulseApiFactory Factory => host.Factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task US006_AC1_last_seven_days_and_upcoming_are_listed_by_start_with_status()
    {
        // Past bookings are created by moving the test clock (the API correctly refuses past bookings).
        var nov20 = new DateOnly(2026, 11, 20);
        var nov28 = new DateOnly(2026, 11, 28);
        var nov29 = new DateOnly(2026, 11, 29);
        host.Clock.Set(Local(nov20, 8));
        using (var early = await Factory.SignInAsync(SpacePulseApiFactory.Emma))
        {
            await early.BookAsync("vega", Local(nov20, 10), Local(nov20, 11)); // older than 7 days → outside default window
        }

        host.Clock.Set(Local(nov28, 8));
        using (var past = await Factory.SignInAsync(SpacePulseApiFactory.Emma))
        {
            await past.BookAsync("vega", Local(nov29, 10), Local(nov29, 11), title: "later cancelled");
            await past.BookAsync("vega", Local(nov28, 10), Local(nov28, 11), title: "completed");
            var toCancel = (await past.MineAsync()).Single(b => b.GetProperty("title").GetString() == "later cancelled");
            using var cancel = await past.CancelBookingAsync(toCancel.Id());
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        host.Clock.Set(Now);
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await emma.BookAsync("lyra", Local(D.AddDays(1), 9), Local(D.AddDays(1), 10));
        await emma.BookAsync("vega", Local(D, 10), Local(D, 11));

        var mine = await emma.MineAsync();

        Assert.Equal(
            [Iso(Local(nov28, 10)), Iso(Local(nov29, 10)), Iso(Local(D, 10)), Iso(Local(D.AddDays(1), 9))],
            mine.Select(b => b.GetProperty("startUtc").GetString()).ToArray());
        Assert.Equal(["Completed", "Cancelled", "Confirmed", "Confirmed"], mine.Select(b => b.GetProperty("status").GetString()).ToArray());
        var cancelledItem = mine[1];
        Assert.Equal(Iso(Local(nov28, 8)), cancelledItem.GetProperty("effectiveEndUtc").GetString());
    }

    [Fact]
    public async Task US006_AC1_explicit_window_filters_and_validates()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await emma.BookAsync("vega", Local(D, 10), Local(D, 11));
        await emma.BookAsync("vega", Local(D.AddDays(2), 10), Local(D.AddDays(2), 11));

        var window = await emma.MineAsync($"?fromUtc={Iso(Local(D, 0))}&toUtc={Iso(Local(D.AddDays(1), 0))}");

        Assert.Single(window);
        foreach (var query in new[]
        {
            $"?fromUtc={Iso(Now)}&toUtc={Iso(Now)}",
            "?fromUtc=2026-12-01T00:00:00%2B01:00",
            "?toUtc=soon",
        })
        {
            using var response = await emma.GetAsync("/api/v1/bookings/mine" + query, Ct);
            await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
        }

        Assert.Equal(2, (await emma.MineAsync($"?fromUtc={Iso(Now)}&toUtc={Iso(Now.AddDays(31))}")).Count);
    }

    /// <summary>ARCH-F2-03 / ARCH-DEC-ITER01-11: B2 window ≤ 31 × 24 h; exactly 31 d accepted, 31 d + 1 ms rejected.</summary>
    [Fact]
    public async Task MyBookings_RangeOver31Days_Returns400()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await emma.BookAsync("vega", Local(D, 10), Local(D, 11));

        Assert.Single(await emma.MineAsync($"?fromUtc={Iso(Now)}&toUtc={Iso(Now.AddDays(31))}"));

        foreach (var to in new[] { Now.AddDays(31).AddMilliseconds(1), Now.AddDays(32), Now.AddDays(100) })
        {
            using var response = await emma.GetAsync($"/api/v1/bookings/mine?fromUtc={Iso(Now)}&toUtc={Iso(to)}", Ct);
            var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
            var messages = problem.GetProperty("errors").GetProperty("toUtc");
            Assert.Equal("The window must not exceed 31 days", Assert.Single(messages.EnumerateArray()).GetString());
        }
    }

    [Fact]
    public async Task SR_BKG_05_my_bookings_returns_only_the_callers_bookings_for_every_role()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var emmas = await emma.BookAsync("vega", Local(D, 10), Local(D, 11));
        var bens = await ben.BookAsync("lyra", Local(D, 10), Local(D, 11));
        var felixs = await felix.BookAsync("orion", Local(D, 10), Local(D, 11));
        var benId = await CreateBookingTests.UserIdAsync(ben);

        Assert.Equal(emmas.Id(), Assert.Single(await emma.MineAsync()).Id());
        Assert.Equal(bens.Id(), Assert.Single(await ben.MineAsync()).Id());
        Assert.Equal(felixs.Id(), Assert.Single(await felix.MineAsync()).Id());
        Assert.Equal(emmas.Id(), Assert.Single(await emma.MineAsync($"?userId={benId}&ownerId={benId}")).Id());
    }

    [Fact]
    public async Task SR_BKG_02_employee_gets_404_for_others_booking_equal_to_unknown_id()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await emma.BookAsync("vega", Local(D, 10), Local(D, 11), title: "EMMA-B3-MARKER");

        using var foreign = await ben.GetAsync($"/api/v1/bookings/{booking.Id()}", Ct);
        using var unknown = await ben.GetAsync($"/api/v1/bookings/{Guid.NewGuid()}", Ct);

        var a = await foreign.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
        var b = await unknown.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
        foreach (var property in new[] { "type", "title", "status", "detail", "code" })
        {
            Assert.Equal(b.GetProperty(property).GetRawText(), a.GetProperty(property).GetRawText());
        }

        Assert.Equal(
            b.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray(),
            a.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain("EMMA-B3-MARKER", a.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SR_BKG_02_owner_and_facility_manager_get_the_full_booking()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var booking = await emma.BookAsync("vega", Local(D, 10), Local(D, 11), title: "Planning");

        foreach (var client in new[] { emma, felix })
        {
            using var response = await client.GetAsync($"/api/v1/bookings/{booking.Id()}", Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.ReadJsonAsync();
            Assert.Equal(booking.Id(), json.Id());
            Assert.Equal("Planning", json.GetProperty("title").GetString());
            Assert.Equal("Confirmed", json.GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task Details_report_derived_completed_status_after_the_end()
    {
        host.Clock.Set(Local(D, 8));
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("vega", Local(D, 9), Local(D, 9, 30));
        host.Clock.Set(Local(D, 9, 30));

        using var response = await emma.GetAsync($"/api/v1/bookings/{booking.Id()}", Ct);

        Assert.Equal("Completed", (await response.ReadJsonAsync()).GetProperty("status").GetString());
        Assert.Equal("Confirmed", await StatusInDatabaseAsync(booking.Id()));
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("%27")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("1")]
    public async Task SR_BKG_08_malformed_booking_id_returns_404_problem(string id)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var get = await emma.GetAsync($"/api/v1/bookings/{id}", Ct);
        using var cancel = await emma.CancelBookingAsync(id);

        await get.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
        await cancel.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
    }

    private async Task<string> StatusInDatabaseAsync(string bookingId)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection(Factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Status FROM booking_bookings WHERE upper(Id) = upper($id)";
        command.Parameters.AddWithValue("$id", bookingId);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }
}
