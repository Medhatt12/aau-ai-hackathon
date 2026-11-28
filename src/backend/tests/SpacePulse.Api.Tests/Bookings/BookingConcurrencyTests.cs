using System.Globalization;
using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>
/// US-005-AC3 / BT-01 (ADR-0004 verification 1, SR-BKG-10) and SR-BKG-09: real host, file-based temp SQLite in WAL
/// mode, requests released together behind a gate, 20 rounds each. Any 5xx fails the test.
/// </summary>
public sealed class BookingConcurrencyTests
{
    private const int Rounds = 20;

    /// <summary>Ten test-only Employee users (V-07), configured as <c>SpacePulse:DemoUsers:{3..12}</c>.</summary>
    private static readonly SpacePulseApiFactory.TestUser[] TenUsers = Enumerable.Range(3, 10)
        .Select(i => new SpacePulseApiFactory.TestUser(
            $"load{i}@spacepulse.local",
            string.Create(CultureInfo.InvariantCulture, $"Load User {i}"),
            "Employee",
            string.Create(CultureInfo.InvariantCulture, $"Load-User-Pass-{i:00}!")))
        .ToArray();

    [Fact]
    public async Task US005_AC3_ten_users_concurrently_booking_the_same_slot_yield_exactly_one_confirmed_booking_20_rounds()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now), ExtraUsers = TenUsers };
        var clients = new List<HttpClient>();
        foreach (var user in TenUsers)
        {
            clients.Add(await factory.SignInAsync(user));
        }

        try
        {
            var start = Local(D, 15);
            var end = Local(D, 16);
            for (var round = 0; round < Rounds; round++)
            {
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var requests = clients.Select(async client =>
                {
                    await gate.Task;
                    var response = await client.CreateBookingAsync("orion", start, end, attendees: 4);
                    return (Client: client, Response: response);
                }).ToList();
                gate.SetResult();
                var results = await Task.WhenAll(requests);

                try
                {
                    Assert.DoesNotContain(results, r => (int)r.Response.StatusCode >= 500);
                    var winners = results.Where(r => r.Response.StatusCode == HttpStatusCode.Created).ToList();
                    var losers = results.Where(r => r.Response.StatusCode == HttpStatusCode.Conflict).ToList();
                    Assert.Single(winners);
                    Assert.Equal(9, losers.Count);
                    foreach (var loser in losers)
                    {
                        await loser.Response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.room-conflict", "Room already booked");
                    }

                    Assert.Equal(1, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings WHERE Status = 'Confirmed'"));
                    Assert.Equal(4, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_room_slot_claims"));
                    Assert.Equal(4, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_user_slot_claims"));

                    // The winner cancels, so per-user limits never interfere and cancel → rebook is proven every round.
                    var booking = await winners[0].Response.ReadJsonAsync();
                    using var cancel = await winners[0].Client.CancelBookingAsync(booking.Id());
                    Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
                    Assert.Equal(0, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_room_slot_claims"));
                }
                finally
                {
                    foreach (var result in results)
                    {
                        result.Response.Dispose();
                    }
                }
            }

            Assert.Equal(Rounds, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings WHERE Status = 'Cancelled'"));
        }
        finally
        {
            clients.ForEach(c => c.Dispose());
        }
    }

    [Fact]
    public async Task SR_BKG_09_ten_parallel_requests_of_one_user_for_different_rooms_and_times_exactly_five_succeed_20_rounds()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        string[] rooms = ["orion", "vega", "lyra", "nova", "polaris", "cygnus", "atlas", "orion", "vega", "lyra"];

        for (var round = 0; round < Rounds; round++)
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var requests = Enumerable.Range(0, 10).Select(async i =>
            {
                await gate.Task;
                return await emma.CreateBookingAsync(rooms[i], Local(D, 8 + i), Local(D, 9 + i), attendees: 1);
            }).ToList();
            gate.SetResult();
            var responses = await Task.WhenAll(requests);

            try
            {
                Assert.DoesNotContain(responses, r => (int)r.StatusCode >= 500);
                var created = responses.Where(r => r.StatusCode == HttpStatusCode.Created).ToList();
                var rejected = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();
                Assert.Equal(5, created.Count);
                Assert.Equal(5, rejected.Count);
                foreach (var response in rejected)
                {
                    await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.limit-reached", "You can have at most 5 upcoming bookings");
                }

                Assert.Equal(5, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings WHERE Status = 'Confirmed'"));
                Assert.Equal(20, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_user_slot_claims"));

                foreach (var response in created)
                {
                    var booking = await response.ReadJsonAsync();
                    using var cancel = await emma.CancelBookingAsync(booking.Id());
                    Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
                }
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }
        }
    }

    [Fact]
    public async Task SR_BKG_09_parallel_overlapping_requests_of_one_user_yield_exactly_one_booking()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        string[] rooms = ["orion", "vega", "lyra", "nova", "polaris", "cygnus", "atlas"];

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = rooms.Select(async room =>
        {
            await gate.Task;
            return await emma.CreateBookingAsync(room, Local(D, 10), Local(D, 11), attendees: 1);
        }).ToList();
        gate.SetResult();
        var responses = await Task.WhenAll(requests);

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.user-overlap", "You already have a booking at this time");
        }

        Assert.Equal(1, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }
}
