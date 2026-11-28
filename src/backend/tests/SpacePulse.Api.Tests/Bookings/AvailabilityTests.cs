using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>R2 — US-003 AC1–AC4 (cancel variant, V-03), design §4 steps 1–6 on R2, SR-BKG-07/12.</summary>
public sealed class AvailabilityTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private SpacePulseApiFactory Factory => host.Factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task US003_AC1_booked_room_is_not_offered_and_free_rooms_are_listed_sorted_by_name()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var response = await emma.AvailabilityAsync(Local(D, 10, 30), Local(D, 11, 30), 4);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rooms = (await response.ReadJsonAsync()).EnumerateArray().ToList();
        var ids = rooms.Select(r => r.GetProperty("roomId").GetString()!).ToList();
        Assert.Contains("vega", ids);
        Assert.Contains("lyra", ids);
        Assert.DoesNotContain("orion", ids);
        Assert.Equal(["atlas", "cygnus", "lyra", "polaris", "vega"], ids);
        Assert.All(rooms, r => Assert.True(r.GetProperty("capacity").GetInt32() >= 4));
        var names = rooms.Select(r => r.GetProperty("name").GetString()!).ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal).ToList(), names);
    }

    [Fact]
    public async Task US003_AC2_only_rooms_with_enough_capacity_are_listed()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));

        var ids = await emma.AvailableRoomIdsAsync(Local(D, 10, 30), Local(D, 11, 30), 8);

        Assert.Equal(["cygnus", "lyra", "polaris"], ids);
    }

    [Fact]
    public async Task US003_AC2_more_attendees_than_any_room_returns_an_empty_list()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        Assert.Empty(await emma.AvailableRoomIdsAsync(Local(D, 10), Local(D, 11), 13));
    }

    public static TheoryData<string, string, string> InvalidSearches() => new()
    {
        { Iso(Local(D, 11)), Iso(Local(D, 10)), "End time must be after start time" },
        { Iso(Local(D, 10)), Iso(Local(D, 14, 15)), "Duration must be between 15 minutes and 4 hours" },
        { Iso(Local(new DateOnly(2026, 12, 16), 10)), Iso(Local(new DateOnly(2026, 12, 16), 11)), "Bookings are possible up to 14 days ahead" },
        { Iso(Local(D, 21, 30)), Iso(Local(D, 22, 30)), "Bookable hours are 07:00\u201322:00" },
        { Iso(Local(D, 6, 45)), Iso(Local(D, 7, 30)), "Bookable hours are 07:00\u201322:00" },
        { Iso(Local(D, 10, 10)), Iso(Local(D, 11)), "Start and end must be on 15-minute boundaries" },
        { Iso(Local(new DateOnly(2026, 12, 1), 8)), Iso(Local(new DateOnly(2026, 12, 1), 10)), "Bookings cannot start before the current 15-minute slot" },
    };

    [Theory]
    [MemberData(nameof(InvalidSearches))]
    public async Task US003_AC3_invalid_search_names_the_violated_limit_and_returns_no_results(string start, string end, string detail)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync($"/api/v1/rooms/availability?startUtc={start}&endUtc={end}&attendees=2", Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, ExpectedCode(detail), detail);
        Assert.False(problem.TryGetProperty("rooms", out _));
    }

    [Theory]
    [InlineData("attendees=abc")]
    [InlineData("attendees=0")]
    [InlineData("attendees=-1")]
    [InlineData("attendees=1e3")]
    [InlineData("attendees=2.5")]
    [InlineData("attendees=99999999999")]
    [InlineData("attendees=%2B3")]
    [InlineData("")]
    public async Task SR_BKG_12_attendees_non_numeric_huge_or_missing_returns_400(string attendees)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync($"/api/v1/rooms/availability?startUtc={Iso(Local(D, 10))}&endUtc={Iso(Local(D, 11))}&{attendees}", Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("attendees", out _));
    }

    [Theory]
    [InlineData("startUtc=2026-12-02T10:00:00%2B01:00&endUtc=2026-12-02T10:00:00.000Z")]
    [InlineData("startUtc=2026-12-02T09:00:00&endUtc=2026-12-02T10:00:00.000Z")]
    [InlineData("endUtc=2026-12-02T10:00:00.000Z")]
    public async Task SR_BKG_12_non_utc_or_missing_times_return_400(string query)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync($"/api/v1/rooms/availability?{query}&attendees=2", Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("startUtc", out _));
    }

    [Fact]
    public async Task US003_AC4_cancelled_booking_frees_the_room_for_search_and_booking()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await ben.BookAsync("orion", Local(D, 10), Local(D, 11));
        Assert.DoesNotContain("orion", await emma.AvailableRoomIdsAsync(Local(D, 10, 15), Local(D, 11), 4));

        using (var cancel = await ben.CancelBookingAsync(booking.Id()))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        Assert.Contains("orion", await emma.AvailableRoomIdsAsync(Local(D, 10, 15), Local(D, 11), 4));
        Assert.Contains("orion", await emma.AvailableRoomIdsAsync(Local(D, 10), Local(D, 11), 4));
        await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
    }

    [Fact]
    public async Task Back_to_back_slot_is_available_half_open()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));

        Assert.Contains("orion", await ben.AvailableRoomIdsAsync(Local(D, 11), Local(D, 12), 2));
        Assert.Contains("orion", await ben.AvailableRoomIdsAsync(Local(D, 9), Local(D, 10), 2));
        Assert.DoesNotContain("orion", await ben.AvailableRoomIdsAsync(Local(D, 10, 45), Local(D, 11, 15), 2));
    }

    [Fact]
    public async Task SR_BKG_07_availability_items_have_exactly_the_room_properties()
    {
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11), title: "R2-TITLE-MARKER");
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.AvailabilityAsync(Local(D, 9), Local(D, 12), 1);
        var body = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("R2-TITLE-MARKER", body, StringComparison.Ordinal);
        foreach (var room in (await response.ReadJsonAsync()).EnumerateArray())
        {
            Assert.Equal(
                ["capacity", "equipment", "name", "roomId"],
                room.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).ToArray());
        }
    }

    private static string ExpectedCode(string detail) => detail switch
    {
        "End time must be after start time" => "validation.failed",
        "Duration must be between 15 minutes and 4 hours" => "booking.duration-out-of-range",
        "Bookings are possible up to 14 days ahead" => "booking.outside-horizon",
        "Start and end must be on 15-minute boundaries" => "booking.misaligned",
        "Bookings cannot start before the current 15-minute slot" => "booking.start-in-past",
        _ => "booking.outside-bookable-hours",
    };
}
