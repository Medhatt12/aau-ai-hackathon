using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>
/// B5 manual check-in (US-012-AC1…AC5, design §4.5 order and texts; SR-REL-04/08) and S1 timers (design §4.7; US-011-AC7,
/// SR-REL-07) over HTTP. Evaluator off (fixture default); release-dependent cases live in <see cref="GhostReleaseApiTests"/>.
/// Emma's booking: Orion 10:00–11:00 on D (window 09:50–10:10, Europe/Vienna).
/// </summary>
public sealed class CheckInApiTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static DateTimeOffset At(int hour, int minute, int second = 0) => Local(D, hour, minute).AddSeconds(second);

    private async Task<(HttpClient Emma, string Id)> EmmaBookingAsync()
    {
        host.Clock.Set(At(9, 0)); // sessions slide for 8 h of server time: sign in on day D
        var emma = await host.Factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("orion", At(10, 0), At(11, 0));
        var window = booking.GetProperty("checkInWindow");
        Assert.Equal((At(9, 50), At(10, 10)), (window.Time("opensAtUtc"), window.Time("graceExpiresAtUtc")));
        return (emma, booking.Id());
    }

    [Fact]
    public async Task US012_AC1_check_in_at_0955_is_CheckedIn_manual()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(9, 55));

        using var response = await emma.CheckInAsync(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = await response.ReadJsonAsync();
        Assert.Equal("CheckedIn", booking.Status());
        Assert.Equal("Manual", booking.GetProperty("checkIn").GetProperty("method").GetString());
        Assert.Equal(At(9, 55), booking.GetProperty("checkIn").Time("atUtc"));
        Assert.Empty(booking.Flags());
        Assert.Equal("CheckedIn", Assert.Single(await emma.MineAsync()).Status());
    }

    [Fact]
    public async Task US012_AC2_check_in_at_0945_is_rejected_with_opening_time()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(9, 45));

        using var response = await emma.CheckInAsync(id);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.check-in-not-open", "Check-in opens at 09:50");
        Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status());
    }

    [Fact]
    public async Task US012_AC3_CheckIn_OtherEmployee_Returns403Unchanged_and_CheckIn_FacilityManager_Returns403()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        using var ben = await host.Factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var felix = await host.Factory.SignInAsync(SpacePulseApiFactory.Felix);

        // CheckIn_OtherEmployee_OutsideWindow_Returns403NotWindowError (SR-REL-04: authz before window/state rules).
        host.Clock.Set(At(9, 45));
        using (var outside = await ben.CheckInAsync(id))
        {
            await outside.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        host.Clock.Set(At(9, 55));
        using (var asBen = await ben.CheckInAsync(id))
        {
            await asBen.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (var asFelix = await felix.CheckInAsync(id))
        {
            await asFelix.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        var unchanged = await emma.GetBookingAsync(id);
        Assert.Equal(("Confirmed", JsonValueKind.Null), (unchanged.Status(), unchanged.GetProperty("checkIn").ValueKind));
    }

    [Theory]
    [InlineData("6f9619ff-8b86-4d11-b42d-00c04fc964ff")]
    [InlineData("not-a-guid")]
    public async Task CheckIn_UnknownId_Returns404(string id)
    {
        using var emma = await host.Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.CheckInAsync(id);

        await response.AssertProblemAsync(HttpStatusCode.NotFound, "resource.not-found", "Booking not found");
    }

    [Fact]
    public async Task US012_AC4_manual_check_in_on_an_Unknown_room_is_CheckedIn_without_flag()
    {
        var (emma, id) = await EmmaBookingAsync(); // no telemetry ⇒ Orion is Unknown/Stale
        using var _ = emma;
        host.Clock.Set(At(10, 5));

        using var response = await emma.CheckInAsync(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var booking = await response.ReadJsonAsync();
        Assert.Equal("CheckedIn", booking.Status());
        Assert.Empty(booking.Flags());
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("ghost").ValueKind);
    }

    [Fact]
    public async Task US012_AC5_CheckIn_Twice_Idempotent_OneAuditRow()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(9, 55));
        using var first = await emma.CheckInAsync(id);
        host.Clock.Set(At(10, 1));

        using var second = await emma.CheckInAsync(id);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(At(9, 55), (await second.ReadJsonAsync()).GetProperty("checkIn").Time("atUtc"));
        Assert.Single(host.Factory.Logs.Entries, e => e.Contains($"Booking {id} in room orion checked in by user", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Check_in_of_a_cancelled_booking_is_rejected()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        using (var cancel = await emma.CancelBookingAsync(id))
        {
            Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        }

        host.Clock.Set(At(9, 55));
        using var response = await emma.CheckInAsync(id);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking was cancelled");
    }

    [Theory]
    [InlineData(0, HttpStatusCode.OK)] // exactly at grace expiry: inclusive
    [InlineData(1, HttpStatusCode.Conflict)] // grace expiry + 1 ms
    public async Task Check_in_window_closes_exactly_at_grace_expiry_server_time(int extraMilliseconds, HttpStatusCode expected)
    {
        // SR-REL-08: graceEnd ± 1 ms on the server clock.
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(10, 10).AddMilliseconds(extraMilliseconds));

        using var response = await emma.CheckInAsync(id);

        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        else
        {
            await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.check-in-closed", "Check-in closed at 10:10");
        }
    }

    [Fact]
    public async Task Check_in_after_the_end_is_closed()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(11, 0));

        using var response = await emma.CheckInAsync(id);

        await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.check-in-closed", "Check-in closed at 10:10");
    }

    [Fact]
    public async Task CheckIn_BodyWithAtUtc_Ignored()
    {
        // SR-REL-08: no time field is bound; check-in time = server time.
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;
        host.Clock.Set(At(9, 58));

        using var response = await emma.CheckInAsync(id, new { atUtc = Iso(At(9, 51)), method = "Presence", checkedInAtUtc = Iso(At(9, 51)) });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var checkIn = (await response.ReadJsonAsync()).GetProperty("checkIn");
        Assert.Equal((At(9, 58), "Manual"), (checkIn.Time("atUtc"), checkIn.GetProperty("method").GetString()));
    }

    [Fact]
    public async Task Booking_resource_emits_checkIn_and_ghost_as_null_and_window_from_persisted_columns()
    {
        var (emma, id) = await EmmaBookingAsync();
        using var _ = emma;

        var booking = await emma.GetBookingAsync(id);

        Assert.Equal(JsonValueKind.Null, booking.GetProperty("checkIn").ValueKind);
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("ghost").ValueKind);
        Assert.Equal(JsonValueKind.Null, booking.GetProperty("releaseRewardEligible").ValueKind);
        Assert.Equal(At(9, 50).ToUnixTimeMilliseconds(), await host.Factory.ScalarAsync("SELECT CheckInOpensAtUtc FROM booking_bookings"));
        Assert.Equal(At(10, 10).ToUnixTimeMilliseconds(), await host.Factory.ScalarAsync("SELECT GraceExpiresAtUtc FROM booking_bookings"));
    }

    [Fact]
    public async Task Timers_default_values_have_no_overrides()
    {
        using var emma = await host.Factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync("/api/v1/settings/timers", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """{"timeZone":"Europe/Vienna","checkInLeadSeconds":600,"gracePeriodSeconds":600,"staleThresholdSeconds":30,"overrides":[]}""",
            await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public void Settings_routes_are_read_only()
    {
        // SR-REL-07 route matrix: no unsafe method under /settings (timers come from configuration only).
        _ = host.Factory.Server;
        var settings = host.Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/v1/settings", StringComparison.Ordinal) == true)
            .SelectMany(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"])
            .ToList();

        Assert.NotEmpty(settings);
        Assert.All(settings, method => Assert.Equal("GET", method)); // S1 + E2 (v1.2): GET only
    }
}

/// <summary>S1 with configured overrides (separate hosts: timers are startup configuration).</summary>
public sealed class TimerSettingsApiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Timers_DemoGrace_ReportedAsOverride()
    {
        // US-011-AC7 / BT-20 (API part): demo grace 60 s ⇒ overrides = ["gracePeriodSeconds"] ⇒ SPA "1 min (demo setting)".
        using var factory = new SpacePulseApiFactory
        {
            Time = new TestClock(Now),
            Settings = new Dictionary<string, string?> { ["SpacePulse:Timers:GracePeriodSeconds"] = "60" },
        };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync("/api/v1/settings/timers", Ct);

        var timers = await response.ReadJsonAsync();
        Assert.Equal(60, timers.GetProperty("gracePeriodSeconds").GetInt32());
        Assert.Equal(["gracePeriodSeconds"], timers.GetProperty("overrides").EnumerateArray().Select(o => o.GetString()));

        // The demo grace is also what a new booking persists: window = [max(start − 600 s, created), max(start, created) + 60 s].
        var booking = await emma.BookAsync("orion", Local(D, 10), Local(D, 11));
        Assert.Equal(Local(D, 10, 1), booking.GetProperty("checkInWindow").Time("graceExpiresAtUtc"));
    }

    [Fact]
    public async Task Timers_stale_threshold_comes_from_occupancy_and_is_reported_as_override()
    {
        using var factory = new SpacePulseApiFactory
        {
            Time = new TestClock(Now),
            Settings = new Dictionary<string, string?> { ["SpacePulse:Timers:StaleThresholdSeconds"] = "120" },
        };
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);

        using var response = await felix.GetAsync("/api/v1/settings/timers", Ct);

        var timers = await response.ReadJsonAsync();
        Assert.Equal(120, timers.GetProperty("staleThresholdSeconds").GetInt32());
        Assert.Equal(["staleThresholdSeconds"], timers.GetProperty("overrides").EnumerateArray().Select(o => o.GetString()));
    }
}
