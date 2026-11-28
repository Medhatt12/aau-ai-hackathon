using System.Net;
using System.Text.Json;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>B1 — US-004 AC1–AC9, US-005 AC1/AC2/AC4, design §4 rows (BT-03), SR-BKG-01/07/13.</summary>
public sealed class CreateBookingTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private SpacePulseApiFactory Factory => host.Factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task US004_AC1_booking_is_confirmed_listed_in_my_bookings_and_blocks_the_slot_for_others()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var start = Local(D, 14);
        var end = Local(D, 15);

        using var response = await emma.CreateBookingAsync("vega", start, end, 3, "Sprint review");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var booking = await response.ReadJsonAsync();
        Assert.Equal($"/api/v1/bookings/{booking.Id()}", response.Headers.Location?.OriginalString);
        Assert.Equal("Confirmed", booking.GetProperty("status").GetString());
        Assert.Equal("vega", booking.GetProperty("roomId").GetString());
        Assert.Equal("Sprint review", booking.GetProperty("title").GetString());
        Assert.Equal(3, booking.GetProperty("attendees").GetInt32());
        Assert.Equal(Iso(start), booking.GetProperty("startUtc").GetString());
        Assert.Equal(Iso(end), booking.GetProperty("endUtc").GetString());
        Assert.Equal(Iso(end), booking.GetProperty("effectiveEndUtc").GetString());
        Assert.Equal(Iso(Now), booking.GetProperty("createdAtUtc").GetString());
        Assert.Empty(booking.GetProperty("flags").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("checkIn").ValueKind);
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("ghost").ValueKind);
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("releaseRewardEligible").ValueKind);
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("cancelReason").ValueKind);
        var window = booking.GetProperty("checkInWindow");
        Assert.Equal(Iso(start.AddMinutes(-10)), window.GetProperty("opensAtUtc").GetString());
        Assert.Equal(Iso(start.AddMinutes(10)), window.GetProperty("graceExpiresAtUtc").GetString());

        var mine = await emma.MineAsync();
        Assert.Equal(booking.Id(), Assert.Single(mine).Id());
        Assert.DoesNotContain("vega", await ben.AvailableRoomIdsAsync(start, end, 1));
        using var conflict = await ben.CreateBookingAsync("vega", start, end);
        await conflict.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
        Assert.Equal(1, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings WHERE Status = 'Confirmed'"));
    }

    [Theory]
    [InlineData(14, 0, 18, 15)] // 4 h 15 min
    [InlineData(10, 0, 14, 30)] // 4 h 30 min
    public async Task US004_AC2_duration_over_four_hours_is_rejected(int startHour, int startMinute, int endHour, int endMinute)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingAsync("vega", Local(D, startHour, startMinute), Local(D, endHour, endMinute));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.duration-out-of-range", "Duration must be between 15 minutes and 4 hours");
    }

    [Fact]
    public async Task US004_AC2_boundaries_fifteen_minutes_and_four_hours_are_accepted()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        await emma.BookAsync("vega", Local(D, 8), Local(D, 8, 15));
        await emma.BookAsync("vega", Local(D, 9), Local(D, 13));
    }

    [Fact]
    public async Task US004_AC2_ten_minute_request_fails_alignment_first_per_design_order()
    {
        // A 10-minute slot cannot be 15-minute aligned; design §4 evaluates alignment (step 2) before duration (step 3).
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingAsync("vega", Local(D, 14), Local(D, 14, 10));

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.misaligned", "Start and end must be on 15-minute boundaries");
    }

    [Fact]
    public async Task US004_AC3_start_before_the_current_slot_is_rejected_and_current_slot_is_accepted()
    {
        host.Clock.Set(Local(D, 13, 20));
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using (var past = await emma.CreateBookingAsync("vega", Local(D, 13), Local(D, 14)))
        {
            await past.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.start-in-past", "Bookings cannot start before the current 15-minute slot");
        }

        await emma.BookAsync("vega", Local(D, 13, 15), Local(D, 14));
    }

    [Fact]
    public async Task US004_AC4_fourteen_days_ahead_is_accepted_and_fifteen_days_is_rejected()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, Vienna).DateTime);

        await emma.BookAsync("vega", Local(today.AddDays(14), 21), Local(today.AddDays(14), 22));
        using var tooFar = await emma.CreateBookingAsync("vega", Local(today.AddDays(15), 7), Local(today.AddDays(15), 8));

        await tooFar.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.outside-horizon", "Bookings are possible up to 14 days ahead");
    }

    [Fact]
    public async Task US004_AC5_overlapping_booking_of_the_same_user_in_another_room_is_rejected()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        await emma.BookAsync("vega", Local(D, 14), Local(D, 15));

        using var response = await emma.CreateBookingAsync("lyra", Local(D, 14, 30), Local(D, 15, 30));

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.user-overlap", "You already have a booking at this time");
        Assert.Single(await emma.MineAsync());
    }

    [Fact]
    public async Task US004_AC5_sixth_active_future_booking_is_rejected_and_a_cancel_frees_the_quota()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var bookings = new List<JsonElement>();
        for (var i = 0; i < 5; i++)
        {
            bookings.Add(await emma.BookAsync("vega", Local(D, 8 + i), Local(D, 9 + i)));
        }

        using (var sixth = await emma.CreateBookingAsync("vega", Local(D, 15), Local(D, 16)))
        {
            await sixth.AssertProblemAsync(HttpStatusCode.Conflict, "booking.limit-reached", "You can have at most 5 upcoming bookings");
        }

        using (var cancel = await emma.CancelBookingAsync(bookings[0].Id()))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        await emma.BookAsync("vega", Local(D, 15), Local(D, 16));
    }

    [Theory]
    [InlineData("2026-12-02T13:10:00.000Z", "2026-12-02T14:00:00.000Z")] // start 14:10 local (US-004-AC6)
    [InlineData("2026-12-02T13:00:00.000Z", "2026-12-02T13:50:00.000Z")] // end not aligned
    [InlineData("2026-12-02T13:00:30.000Z", "2026-12-02T14:00:00.000Z")] // seconds
    [InlineData("2026-12-02T13:00:00.001Z", "2026-12-02T14:00:00.000Z")] // milliseconds
    public async Task US004_AC6_misaligned_times_are_rejected(string start, string end)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingRawAsync(new { roomId = "vega", startUtc = start, endUtc = end, attendees = 2 });

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.misaligned", "Start and end must be on 15-minute boundaries");
    }

    [Fact]
    public async Task US004_AC7_attendees_over_capacity_are_rejected_with_the_capacity()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingAsync("orion", Local(D, 10), Local(D, 11), attendees: 7);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.capacity-exceeded", "Room capacity is 6");
        await emma.BookAsync("orion", Local(D, 10), Local(D, 11), attendees: 6);
    }

    [Theory]
    [InlineData(21, 30, 22, 30)]
    [InlineData(6, 45, 7, 30)]
    [InlineData(22, 0, 22, 15)]
    [InlineData(23, 0, 24, 0)] // end at local midnight = next day
    public async Task US004_AC9_outside_bookable_hours_is_rejected(int startHour, int startMinute, int endHour, int endMinute)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var end = endHour == 24 ? Local(D.AddDays(1), 0) : Local(D, endHour, endMinute);

        using var response = await emma.CreateBookingAsync("vega", Local(D, startHour, startMinute), end);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.outside-bookable-hours", "Bookable hours are 07:00\u201322:00");
    }

    [Fact]
    public async Task US004_AC9_first_and_last_bookable_hour_are_accepted()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        await emma.BookAsync("vega", Local(D, 21), Local(D, 22));
        await emma.BookAsync("vega", Local(D, 7), Local(D, 8));
    }

    [Fact]
    public async Task Booking_on_a_dst_change_day_maps_local_time_to_the_correct_utc_instant()
    {
        // Europe/Vienna switches to CEST on 2027-03-28 at 02:00 local: 09:00 local = 07:00Z (UTC+2).
        host.Clock.Set(new DateTimeOffset(2027, 3, 27, 8, 0, 0, TimeSpan.Zero));
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var day = new DateOnly(2027, 3, 28);

        var booking = await emma.BookAsync("vega", Local(day, 9), Local(day, 10));
        await emma.BookAsync("vega", Local(day, 7), Local(day, 7, 15));
        using var early = await emma.CreateBookingAsync("lyra", Local(day, 6, 45), Local(day, 7, 30));

        Assert.Equal("2027-03-28T07:00:00.000Z", booking.GetProperty("startUtc").GetString());
        Assert.Equal("2027-03-28T05:00:00.000Z", Iso(Local(day, 7)));
        await early.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.outside-bookable-hours", "Bookable hours are 07:00\u201322:00");
    }

    [Fact]
    public async Task US005_AC1_conflicting_request_is_rejected_and_nothing_is_persisted_for_ben()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var response = await ben.CreateBookingAsync("orion", Local(D, 10, 30), Local(D, 11, 30));

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
        Assert.Empty(await ben.MineAsync());
        Assert.Equal(1, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
        Assert.Equal(4, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_room_slot_claims"));
    }

    [Fact]
    public async Task US005_AC2_back_to_back_booking_is_accepted_half_open_intervals()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        await ben.BookAsync("orion", Local(D, 11), Local(D, 12));
        await ben.BookAsync("orion", Local(D, 9), Local(D, 10));
    }

    [Fact]
    public async Task US005_AC4_conflict_sent_directly_to_the_api_is_rejected_identically()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        // Raw JSON without any UI pre-validation, exact same slot, extra unknown fields.
        using var request = HttpTestExtensions.JsonPost("/api/v1/bookings", new { });
        request.Content = HttpTestExtensions.RawJson(
            $"{{\"roomId\":\"orion\",\"startUtc\":\"{Iso(Local(D, 10))}\",\"endUtc\":\"{Iso(Local(D, 11))}\",\"attendees\":1,\"force\":true}}");
        using var direct = await ben.SendAsync(request, Ct);
        using var viaHelper = await ben.CreateBookingAsync("orion", Local(D, 10, 30), Local(D, 11, 30));

        var a = await direct.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
        var b = await viaHelper.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
        Assert.Equal(a.GetProperty("title").GetString(), b.GetProperty("title").GetString());
        Assert.Empty(await ben.MineAsync());
    }

    public static TheoryData<string, string> InvalidBodies() => new()
    {
        { """{"startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "roomId" },
        { """{"roomId":"  ","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "roomId" },
        { """{"roomId":"vega","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "startUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02T10:00:00+01:00","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "startUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "startUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000z","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "startUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02","endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""", "startUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"tomorrow","attendees":2}""", "endUtc" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z"}""", "attendees" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":0}""", "attendees" },
        { """{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":-3}""", "attendees" },
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Step1_invalid_fields_return_validation_failed_naming_the_field(string json, string field)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var request = HttpTestExtensions.JsonPost("/api/v1/bookings", new { });
        request.Content = HttpTestExtensions.RawJson(json);

        using var response = await emma.SendAsync(request, Ct);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"errors.{field} expected");
        Assert.Equal(0, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
    }

    [Theory]
    [InlineData("""{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":"abc"}""")]
    [InlineData("""{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":2.5}""")]
    [InlineData("""{"roomId":"vega","startUtc":"2026-12-02T09:00:00.000Z","endUtc":"2026-12-02T10:00:00.000Z","attendees":1e20}""")]
    [InlineData("""{"roomId":"vega","startUtc":123,"endUtc":"2026-12-02T10:00:00.000Z","attendees":2}""")]
    [InlineData("""[]""")]
    [InlineData("""null""")]
    [InlineData("""{"roomId":"vega",""")]
    public async Task Step1_malformed_json_or_types_return_validation_failed_never_500(string json)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var request = HttpTestExtensions.JsonPost("/api/v1/bookings", new { });
        request.Content = HttpTestExtensions.RawJson(json);

        using var response = await emma.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task Step1b_end_not_after_start_returns_the_end_time_message()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var equal = await emma.CreateBookingAsync("vega", Local(D, 10), Local(D, 10));
        using var before = await emma.CreateBookingAsync("vega", Local(D, 10), Local(D, 9));

        var problem = await equal.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "End time must be after start time");
        Assert.True(problem.GetProperty("errors").TryGetProperty("endUtc", out _));
        await before.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "End time must be after start time");
    }

    [Fact]
    public async Task Step7_unknown_room_returns_404_room_not_found()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingAsync("andromeda", Local(D, 10), Local(D, 11));

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Room not found");
    }

    [Fact]
    public async Task Validation_order_first_failing_step_wins()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var past = Local(new DateOnly(2026, 11, 30), 10);

        // Misaligned (step 2) beats in-the-past (step 4) and unknown room (step 7).
        using (var r = await emma.CreateBookingRawAsync(new { roomId = "andromeda", startUtc = Iso(past.AddMinutes(5)), endUtc = Iso(past.AddHours(1)), attendees = 50 }))
        {
            await r.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.misaligned");
        }

        // Duration (step 3) beats in-the-past (step 4).
        using (var r = await emma.CreateBookingAsync("vega", past, past.AddHours(5)))
        {
            await r.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.duration-out-of-range");
        }

        // Slot rules (steps 2–6) beat unknown room (step 7); unknown room beats capacity (step 8).
        using (var r = await emma.CreateBookingAsync("andromeda", Local(D, 21, 30), Local(D, 22, 30)))
        {
            await r.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.outside-bookable-hours");
        }

        using (var r = await emma.CreateBookingAsync("andromeda", Local(D, 10), Local(D, 11), attendees: 99))
        {
            await r.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found");
        }

        // Room conflict (step 9) beats user overlap (step 10).
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        await ben.BookAsync("orion", Local(D, 10), Local(D, 11));
        await emma.BookAsync("lyra", Local(D, 10), Local(D, 11));
        using (var r = await emma.CreateBookingAsync("orion", Local(D, 10), Local(D, 11)))
        {
            await r.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict");
        }
    }

    [Fact]
    public async Task SR_BKG_01_body_with_other_user_status_id_and_timestamps_is_not_bound()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var benId = await UserIdAsync(ben);
        var suppliedId = Guid.NewGuid().ToString();

        var booking = await emma.CreateBookingRawAsync(new
        {
            roomId = "vega",
            startUtc = Iso(Local(D, 10)),
            endUtc = Iso(Local(D, 11)),
            attendees = 2,
            userId = benId,
            ownerId = benId,
            status = "CheckedIn",
            bookingId = suppliedId,
            id = suppliedId,
            organizationId = Guid.NewGuid(),
            createdAtUtc = "2020-01-01T00:00:00.000Z",
        });
        Assert.Equal(HttpStatusCode.Created, booking.StatusCode);
        var json = await booking.ReadJsonAsync();
        booking.Dispose();

        Assert.Equal("Confirmed", json.GetProperty("status").GetString());
        Assert.NotEqual(suppliedId, json.Id());
        Assert.Equal(Iso(Now), json.GetProperty("createdAtUtc").GetString());
        Assert.Equal(json.Id(), Assert.Single(await emma.MineAsync()).Id());
        Assert.Empty(await ben.MineAsync());
    }

    [Fact]
    public async Task SR_BKG_07_room_conflict_problem_contains_no_foreign_booking_data()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var emmas = await emma.BookAsync("orion", Local(D, 10), Local(D, 11), title: "TITLE-MARKER-c0nf");

        using var conflict = await ben.CreateBookingAsync("orion", Local(D, 10), Local(D, 11));
        using var limit = await ben.CreateBookingAsync("orion", Local(D, 10, 30), Local(D, 11));

        foreach (var response in new[] { conflict, limit })
        {
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            Assert.DoesNotContain("TITLE-MARKER-c0nf", body, StringComparison.Ordinal);
            Assert.DoesNotContain("Emma", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(emmas.Id(), body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("TITLE-MARKER-e1\u0000")]
    [InlineData("TITLE-MARKER-e1\nb")]
    [InlineData("TITLE-MARKER-e1\r")]
    [InlineData("TITLE-MARKER-e1\tx")]
    [InlineData("\u202ETITLE-MARKER-e1")]
    [InlineData("\u2066TITLE-MARKER-e1")]
    [InlineData("TITLE-MARKER-e1\u200B")]
    [InlineData("TITLE-MARKER-e1\u200F")]
    [InlineData("\uFEFFTITLE-MARKER-e1")]
    [InlineData("TITLE-MARKER-e1\u0085")]
    public async Task SR_BKG_13_title_with_control_bidi_or_zero_width_characters_is_rejected_without_echo(string title)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CreateBookingAsync("vega", Local(D, 10), Local(D, 11), title: title);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed");
        Assert.True(problem.GetProperty("errors").TryGetProperty("title", out _));
        Assert.DoesNotContain("TITLE-MARKER-e1", problem.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(0, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
    }

    [Fact]
    public async Task SR_BKG_13_unpaired_surrogate_in_title_is_rejected()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var json = $"{{\"roomId\":\"vega\",\"startUtc\":\"{Iso(Local(D, 10))}\",\"endUtc\":\"{Iso(Local(D, 11))}\",\"attendees\":2,\"title\":\"a\\ud800b\"}}";
        using var request = HttpTestExtensions.JsonPost("/api/v1/bookings", new { });
        request.Content = HttpTestExtensions.RawJson(json);

        using var response = await emma.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal(0, await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
    }

    [Fact]
    public async Task SR_BKG_13_title_length_100_is_accepted_and_101_rejected_without_echo()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var hundred = "LENMARK-" + new string('x', 92);
        var hundredOne = hundred + "y";

        using (var tooLong = await emma.CreateBookingAsync("vega", Local(D, 10), Local(D, 11), title: hundredOne))
        {
            var problem = await tooLong.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
            Assert.True(problem.GetProperty("errors").TryGetProperty("title", out _));
            Assert.DoesNotContain("LENMARK", problem.GetRawText(), StringComparison.Ordinal);
        }

        var booking = await emma.BookAsync("vega", Local(D, 10), Local(D, 11), title: hundred);
        Assert.Equal(hundred, booking.GetProperty("title").GetString());
    }

    [Fact]
    public async Task SR_BKG_13_html_title_is_stored_and_returned_verbatim_and_title_is_trimmed_or_null()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        const string html = "<img src=x onerror=alert(1)>";

        var created = await emma.BookAsync("vega", Local(D, 10), Local(D, 11), title: html);
        using var details = await emma.GetAsync($"/api/v1/bookings/{created.Id()}", Ct);
        var trimmed = await emma.BookAsync("vega", Local(D, 12), Local(D, 13), title: "  Sprint review  ");
        var empty = await emma.BookAsync("vega", Local(D, 14), Local(D, 15), title: "   ");
        var none = await emma.BookAsync("vega", Local(D, 16), Local(D, 17));

        Assert.Equal(html, (await details.ReadJsonAsync()).GetProperty("title").GetString());
        Assert.Equal("Sprint review", trimmed.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, empty.GetProperty("title").ValueKind);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("title").ValueKind);
    }

    internal static async Task<string> UserIdAsync(HttpClient client)
    {
        using var me = await client.GetAsync("/api/v1/auth/me", Ct);
        return (await me.ReadJsonAsync()).GetProperty("userId").GetString()!;
    }
}
