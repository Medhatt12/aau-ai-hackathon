using System.Net;
using Microsoft.Data.Sqlite;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>B4 — US-006 AC2/AC3/AC4 (V-09), design §4 B4 rows, SR-BKG-03/13/17.</summary>
public sealed class CancelBookingTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private SpacePulseApiFactory Factory => host.Factory;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task US006_AC2_cancel_sets_cancelled_releases_claims_and_slot_is_bookable_by_others()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, Vienna).DateTime);
        var booking = await emma.BookAsync("orion", Local(today, 11), Local(today, 12)); // starts in 2 h

        using var response = await emma.CancelBookingAsync(booking.Id());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cancelled = await response.ReadJsonAsync();
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Equal(Iso(Now), cancelled.GetProperty("effectiveEndUtc").GetString());
        Assert.Equal(0, await ClaimCountAsync(booking.Id()));
        Assert.Contains("orion", await ben.AvailableRoomIdsAsync(Local(today, 11), Local(today, 12), 2));
        await ben.BookAsync("orion", Local(today, 11), Local(today, 12));
        Assert.Equal("Cancelled", Assert.Single(await emma.MineAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task SR_BKG_03_other_employee_gets_403_and_nothing_changes()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var withoutReason = await ben.CancelBookingAsync(booking.Id());
        using var withReason = await ben.CancelBookingAsync(booking.Id(), "I need the room");

        await withoutReason.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        await withReason.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertUnchangedAsync(emma, booking.Id());
        Assert.Empty(await ben.MineAsync());
    }

    [Fact]
    public async Task SR_BKG_03_other_employee_on_started_booking_gets_403_not_409_or_400()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await Factory.SignInAsync(SpacePulseApiFactory.Ben);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        host.Clock.Set(Local(D, 10, 30));
        using var benLater = await Factory.SignInAsync(SpacePulseApiFactory.Ben);

        using var response = await benLater.CancelBookingAsync(booking.Id());

        await response.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task US006_AC3_facility_manager_needs_a_reason_and_the_reason_is_recorded_with_audit_fields()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        var felixId = await CreateBookingTests.UserIdAsync(felix);

        using (var missing = await felix.CancelBookingAsync(booking.Id()))
        {
            await missing.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.cancel-reason-required", "A reason is required to cancel another user's booking");
        }

        using (var blank = await felix.CancelBookingAsync(booking.Id(), "   "))
        {
            await blank.AssertProblemAsync(HttpStatusCode.BadRequest, "booking.cancel-reason-required", "A reason is required to cancel another user's booking");
        }

        await AssertUnchangedAsync(emma, booking.Id());

        using var ok = await felix.CancelBookingAsync(booking.Id(), "Room maintenance");

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var cancelled = await ok.ReadJsonAsync();
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Equal("Room maintenance", cancelled.GetProperty("cancelReason").GetString());
        using var emmaView = await emma.GetAsync($"/api/v1/bookings/{booking.Id()}", Ct);
        Assert.Equal("Room maintenance", (await emmaView.ReadJsonAsync()).GetProperty("cancelReason").GetString());
        var audit = await AuditAsync(booking.Id());
        Assert.Equal(felixId, audit.ByUserId, ignoreCase: true);
        Assert.Equal("FacilityManager", audit.ByRole);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), audit.AtUnixMs);
        Assert.Equal("Room maintenance", audit.Reason);
        Assert.Equal(0, await ClaimCountAsync(booking.Id()));
    }

    [Fact]
    public async Task SR_BKG_17_owner_cancel_persists_actor_role_and_time_and_optional_reason()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var emmaId = await CreateBookingTests.UserIdAsync(emma);
        var withReason = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        var withoutReason = await emma.BookAsync("orion", Local(D, 12), Local(D, 13));

        using (var a = await emma.CancelBookingAsync(withReason.Id(), "  Not needed  "))
        {
            Assert.Equal("Not needed", (await a.ReadJsonAsync()).GetProperty("cancelReason").GetString());
        }

        using (var b = await emma.CancelBookingAsync(withoutReason.Id()))
        {
            Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        }

        var audit = await AuditAsync(withReason.Id());
        Assert.Equal(emmaId, audit.ByUserId, ignoreCase: true);
        Assert.Equal("Employee", audit.ByRole);
        Assert.Equal(Now.ToUnixTimeMilliseconds(), audit.AtUnixMs);
        Assert.Null((await AuditAsync(withoutReason.Id())).Reason);
    }

    [Fact]
    public async Task Facility_manager_may_cancel_own_booking_without_reason()
    {
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var booking = await felix.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var response = await felix.CancelBookingAsync(booking.Id());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task US006_AC4_started_booking_cannot_be_cancelled()
    {
        host.Clock.Set(Local(D, 9));
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        host.Clock.Set(Local(D, 10));
        using (var atStart = await emma.CancelBookingAsync(booking.Id()))
        {
            await atStart.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking has already started");
        }

        host.Clock.Set(Local(D, 12));
        using (var afterEnd = await emma.CancelBookingAsync(booking.Id()))
        {
            await afterEnd.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking has already started");
        }

        Assert.Equal(4, await ClaimCountAsync(booking.Id()));
        host.Clock.Set(Local(D, 10, 30));
        await AssertUnchangedAsync(emma, booking.Id());
    }

    [Fact]
    public async Task Repeated_cancel_by_the_same_actor_is_idempotent_and_by_another_actor_is_409()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        using var first = await emma.CancelBookingAsync(booking.Id());
        var firstJson = await first.ReadJsonAsync();
        host.Clock.Advance(TimeSpan.FromMinutes(5));

        using var second = await emma.CancelBookingAsync(booking.Id());
        using var byFelix = await felix.CancelBookingAsync(booking.Id(), "Room maintenance");

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondJson = await second.ReadJsonAsync();
        Assert.Equal(firstJson.GetProperty("effectiveEndUtc").GetString(), secondJson.GetProperty("effectiveEndUtc").GetString());
        Assert.Equal("Cancelled", secondJson.GetProperty("status").GetString());
        await byFelix.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking is already cancelled");
    }

    [Fact]
    public async Task Unknown_booking_returns_404()
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CancelBookingAsync(Guid.NewGuid().ToString());

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
    }

    [Theory]
    [InlineData(201)]
    [InlineData(501)]
    public async Task SR_BKG_13_reason_too_long_returns_400_without_echo(int length)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        var reason = "RSNMARK-" + new string('r', length - 8);

        using var response = await emma.CancelBookingAsync(booking.Id(), reason);

        var problem = await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed", "The request is invalid");
        Assert.True(problem.GetProperty("errors").TryGetProperty("reason", out _));
        Assert.DoesNotContain("RSNMARK", problem.GetRawText(), StringComparison.Ordinal);
        await AssertUnchangedAsync(emma, booking.Id());
    }

    [Theory]
    [InlineData("Maintenance\u0000")]
    [InlineData("Line\nbreak")]
    [InlineData("\u202EMaintenance")]
    [InlineData("Zero\u200Dwidth")]
    [InlineData("\uFEFFMaintenance")]
    [InlineData("\u2066Maintenance")]
    [InlineData("Maintenance\u200F")]
    [InlineData("Maintenance\u0085")]
    [InlineData("Tab\tseparated")]
    public async Task SR_BKG_13_reason_with_forbidden_characters_returns_400(string reason)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await Factory.SignInAsync(SpacePulseApiFactory.Felix);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));

        using var response = await felix.CancelBookingAsync(booking.Id(), reason);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed");
        await AssertUnchangedAsync(emma, booking.Id());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("{\"reason\":42}")]
    public async Task Body_that_is_not_a_json_object_returns_400(string json)
    {
        using var emma = await Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        using var request = HttpTestExtensions.JsonPost($"/api/v1/bookings/{booking.Id()}/cancel", new { });
        request.Content = HttpTestExtensions.RawJson(json);

        using var response = await emma.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.BadRequest, "validation.failed");
        await AssertUnchangedAsync(emma, booking.Id());
    }

    private async Task AssertUnchangedAsync(HttpClient owner, string bookingId)
    {
        using var response = await owner.GetAsync($"/api/v1/bookings/{bookingId}", Ct);
        var json = await response.ReadJsonAsync();
        Assert.Equal("Confirmed", json.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.GetProperty("cancelReason").ValueKind);
        Assert.Equal(4, await ClaimCountAsync(bookingId));
        var audit = await AuditAsync(bookingId);
        Assert.Null(audit.ByUserId);
        Assert.Null(audit.AtUnixMs);
    }

    /// <summary>Room + user claim rows of a booking (each 1 h booking holds 4 room claims and 4 user claims → returns room claims, asserting equality).</summary>
    private async Task<long> ClaimCountAsync(string bookingId)
    {
        var room = await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_room_slot_claims WHERE upper(BookingId) = upper($id)", ("$id", bookingId));
        var user = await Factory.ScalarAsync("SELECT COUNT(*) FROM booking_user_slot_claims WHERE upper(BookingId) = upper($id)", ("$id", bookingId));
        Assert.Equal(room, user);
        return room;
    }

    private async Task<(string? ByUserId, string? ByRole, long? AtUnixMs, string? Reason)> AuditAsync(string bookingId)
    {
        await using var connection = new SqliteConnection(Factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CancelledByUserId, CancelledByRole, CancelledAtUtc, CancelReason FROM booking_bookings WHERE upper(Id) = upper($id)";
        command.Parameters.AddWithValue("$id", bookingId);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (
            reader.IsDBNull(0) ? null : reader.GetString(0),
            reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetInt64(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }
}
