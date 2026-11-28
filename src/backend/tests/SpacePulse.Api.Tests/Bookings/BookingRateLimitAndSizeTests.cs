using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>SR-BKG-11 (per-user rate limits, lowered via config) and SR-BKG-12 (16 KB API body limit).</summary>
public sealed class BookingRateLimitAndSizeTests
{
    private const int WriteLimit = 3;
    private const int ReadLimit = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static SpacePulseApiFactory CreateFactory() => new()
    {
        Time = new TestClock(Now),
        Settings = new Dictionary<string, string?>
        {
            ["SpacePulse:Security:UserWritePermitsPerMinute"] = WriteLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["SpacePulse:Security:UserReadPermitsPerMinute"] = ReadLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
        },
    };

    [Fact]
    public async Task CreateBooking_ExceedingLimitWithinWindow_Returns429WithRetryAfter_and_RateLimit_IsPartitionedPerUser()
    {
        using var factory = CreateFactory();
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);

        // B1 and B4 share one write budget per user; any outcome (201/4xx) consumes a permit.
        await emma.BookAsync("vega", Local(D, 8), Local(D, 9));
        using (var cancel = await emma.CancelBookingAsync(Guid.NewGuid().ToString()))
        {
            Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        }

        var limited = await SendUntilLimitedAsync(() => emma.CreateBookingAsync("vega", Local(D, 10), Local(D, 11)), WriteLimit - 2);

        await limited.AssertProblemAsync(HttpStatusCode.TooManyRequests, "request.rate-limited");
        Assert.True(limited.Headers.RetryAfter is not null, "Retry-After header expected");
        limited.Dispose();
        await ben.BookAsync("vega", Local(D, 12), Local(D, 13));
    }

    [Fact]
    public async Task CheckIn_ExceedsWriteBudget_Returns429()
    {
        // SR-REL-05: B5 shares the per-user write budget; the rejected request changes nothing.
        using var factory = CreateFactory();
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var id = (await emma.BookAsync("vega", Local(D, 10), Local(D, 11))).Id(); // 1 write permit
        using (var early = await emma.CheckInAsync(id)) // 2: 409 check-in-not-open (still consumes a permit)
        {
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        }

        var limited = await SendUntilLimitedAsync(() => emma.CheckInAsync(id), WriteLimit - 2);

        await limited.AssertProblemAsync(HttpStatusCode.TooManyRequests, "request.rate-limited");
        limited.Dispose();
        Assert.Equal("Confirmed", Assert.Single(await emma.MineAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Schedule_ExceedingReadLimit_Returns429()
    {
        using var factory = CreateFactory();
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);

        var limited = await SendUntilLimitedAsync(() => emma.ScheduleAsync("orion", Local(D, 0), Local(D, 23)), ReadLimit);

        await limited.AssertProblemAsync(HttpStatusCode.TooManyRequests, "request.rate-limited");
        limited.Dispose();
        using var other = await ben.ScheduleAsync("orion", Local(D, 0), Local(D, 23));
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        using var me = await emma.GetAsync("/api/v1/auth/me", Ct); // non-booking routes are not in this budget
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task CreateBooking_BodyOver16KB_Returns413_and_body_under_limit_is_processed()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var start = Iso(Local(D, 10));
        var end = Iso(Local(D, 11));

        using var tooLarge = await emma.CreateBookingRawAsync(new { roomId = "vega", startUtc = start, endUtc = end, attendees = 2, padding = new string('x', 17 * 1024) });
        using var declared = HttpTestExtensions.JsonPost("/api/v1/bookings", new { });
        declared.Content = HttpTestExtensions.RawJson($"{{\"roomId\":\"vega\",\"startUtc\":\"{start}\",\"endUtc\":\"{end}\",\"attendees\":2,\"padding\":\"{new string('x', 17 * 1024)}\"}}");
        using var tooLargeDeclared = await emma.SendAsync(declared, Ct);
        using var fits = await emma.CreateBookingRawAsync(new { roomId = "vega", startUtc = start, endUtc = end, attendees = 2, padding = new string('x', 15 * 1024) });

        Assert.NotNull(declared.Content.Headers.ContentLength);
        await tooLarge.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "request.too-large");
        await tooLargeDeclared.AssertProblemAsync(HttpStatusCode.RequestEntityTooLarge, "request.too-large");
        Assert.Equal(HttpStatusCode.Created, fits.StatusCode);
        Assert.Single(await emma.MineAsync());
    }

    /// <summary>
    /// Sends until the first 429 (fixed 1-minute window). The first <paramref name="expectedAllowed"/> requests must pass;
    /// a window rollover can only add permits, so a 429 must appear within one more window's budget.
    /// </summary>
    private static async Task<HttpResponseMessage> SendUntilLimitedAsync(Func<Task<HttpResponseMessage>> send, int expectedAllowed)
    {
        for (var i = 0; i < (2 * expectedAllowed) + 3; i++)
        {
            var response = await send();
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.True(i >= expectedAllowed, $"Limited after {i} requests, expected at least {expectedAllowed}");
                return response;
            }

            response.Dispose();
        }

        throw new Xunit.Sdk.XunitException("Rate limit was never applied");
    }
}
