using System.Net;
using System.Text.Json;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>R3 — US-003-AC6, BR-009 visibility (BT-04), SR-BKG-06/12/19, derived status.</summary>
public sealed class ScheduleTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private const string BenTitle = "BEN-TITLE-MARKER-5c1";

    private SpacePulseApiFactory Factory => host.Factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset DayStart => Local(D, 0);

    private static DateTimeOffset DayEnd => Local(D.AddDays(1), 0);

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task US003_AC6_other_employee_sees_only_time_span_and_status_without_name_title_or_id()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await ben.BookAsync("orion", Local(D, 10), Local(D, 11), title: BenTitle);
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.ScheduleAsync("orion", DayStart, DayEnd);
        var body = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var item = Assert.Single((await response.ReadJsonAsync()).EnumerateArray().ToList());
        Assert.Equal(
            ["endUtc", "isOwn", "startUtc", "status"],
            item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(Iso(Local(D, 10)), item.GetProperty("startUtc").GetString());
        Assert.Equal(Iso(Local(D, 11)), item.GetProperty("endUtc").GetString());
        Assert.Equal("Confirmed", item.GetProperty("status").GetString());
        Assert.False(item.GetProperty("isOwn").GetBoolean());
        Assert.DoesNotContain(BenTitle, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Ben", body, StringComparison.Ordinal);
        Assert.DoesNotContain(booking.Id(), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Booker_sees_own_booking_id_title_and_name_with_isOwn()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await ben.BookAsync("orion", Local(D, 10), Local(D, 11), title: BenTitle);

        var item = await SingleItemAsync(ben);

        Assert.Equal(booking.Id(), item.GetProperty("bookingId").GetString());
        Assert.Equal(BenTitle, item.GetProperty("title").GetString());
        Assert.Equal("Ben", item.GetProperty("bookerDisplayName").GetString());
        Assert.True(item.GetProperty("isOwn").GetBoolean());
    }

    [Fact]
    public async Task Facility_manager_sees_title_and_booker_for_others_bookings()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await ben.BookAsync("orion", Local(D, 10), Local(D, 11), title: BenTitle);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);

        var item = await SingleItemAsync(felix);

        Assert.Equal(booking.Id(), item.GetProperty("bookingId").GetString());
        Assert.Equal(BenTitle, item.GetProperty("title").GetString());
        Assert.Equal("Ben", item.GetProperty("bookerDisplayName").GetString());
        Assert.False(item.GetProperty("isOwn").GetBoolean());
        Assert.False(item.TryGetProperty("cancelReason", out _));
        Assert.False(item.TryGetProperty("attendees", out _));
    }

    [Fact]
    public async Task Own_booking_without_title_omits_title_but_keeps_id()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));

        var item = await SingleItemAsync(ben);

        Assert.False(item.TryGetProperty("title", out _));
        Assert.True(item.TryGetProperty("bookingId", out _));
    }

    [Fact]
    public async Task SR_BKG_06_cancelled_bookings_are_omitted_and_items_are_ordered_by_start()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await ben.BookAsync("orion", Local(D, 14), Local(D, 15));
        var cancelled = await ben.BookAsync("orion", Local(D, 12), Local(D, 13), title: "CANCELLED-MARKER");
        await emma.BookAsync("orion", Local(D, 9), Local(D, 10));
        using (var cancel = await ben.CancelBookingAsync(cancelled.Id(), "CANCEL-REASON-MARKER"))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        foreach (var client in new[] { emma, ben })
        {
            using var response = await client.ScheduleAsync("orion", DayStart, DayEnd);
            var body = await response.Content.ReadAsStringAsync(Ct);
            var items = (await response.ReadJsonAsync()).EnumerateArray().ToList();
            Assert.Equal([Iso(Local(D, 9)), Iso(Local(D, 14))], items.Select(i => i.GetProperty("startUtc").GetString()).ToArray());
            Assert.DoesNotContain("CANCELLED-MARKER", body, StringComparison.Ordinal);
            Assert.DoesNotContain("CANCEL-REASON-MARKER", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Window_filter_is_half_open_and_room_scoped()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));
        await ben.BookAsync("vega", Local(D, 12), Local(D, 13));

        using var touching = await ben.ScheduleAsync("orion", Local(D, 11), Local(D, 12));
        using var overlapping = await ben.ScheduleAsync("orion", Local(D, 10, 45), Local(D, 12));

        Assert.Empty((await touching.ReadJsonAsync()).EnumerateArray());
        Assert.Single((await overlapping.ReadJsonAsync()).EnumerateArray());
    }

    [Fact]
    public async Task Ended_booking_is_reported_as_completed()
    {
        host.Clock.Set(Local(D, 8));
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 9), Local(D, 10));
        host.Clock.Set(Local(D, 10));

        var item = await SingleItemAsync(ben);

        Assert.Equal("Completed", item.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("fromUtc=2026-12-02T00:00:00.000Z&toUtc=2026-12-09T00:00:00.001Z")] // > 7 days
    [InlineData("fromUtc=2026-12-02T10:00:00.000Z&toUtc=2026-12-02T10:00:00.000Z")] // to = from
    [InlineData("fromUtc=2026-12-02T10:00:00.000Z&toUtc=2026-12-02T09:00:00.000Z")] // to < from
    [InlineData("fromUtc=2026-12-02T00:00:00%2B01:00&toUtc=2026-12-03T00:00:00.000Z")] // offset
    [InlineData("toUtc=2026-12-03T00:00:00.000Z")] // missing
    [InlineData("fromUtc=yesterday&toUtc=2026-12-03T00:00:00.000Z")]
    public async Task SR_BKG_12_invalid_or_oversized_window_returns_400(string query)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync($"/api/v1/rooms/orion/schedule?{query}", Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
    }

    [Fact]
    public async Task Seven_day_window_is_accepted()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.ScheduleAsync("orion", DayStart, DayStart.AddDays(7));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("andromeda")]
    [InlineData("orion' OR '1'='1")]
    [InlineData("orion;DROP TABLE booking_bookings")]
    public async Task SR_BKG_19_unknown_or_injected_room_id_returns_404(string roomId)
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var response = await ben.ScheduleAsync(roomId, DayStart, DayEnd);

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Room not found");
        Assert.Equal(1, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
    }

    private static async Task<JsonElement> SingleItemAsync(HttpClient client)
    {
        using var response = await client.ScheduleAsync("orion", DayStart, DayEnd);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.Single((await response.ReadJsonAsync()).EnumerateArray().ToList());
    }
}
