using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Data.Sqlite;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>
/// US-003-AC5 / BT-07 (PO-DEC-ITER01-3): test-only fixture of 50 rooms (7 seeded + 43 inserted by raw SQL here, never
/// in the product seed) with 200 bookings on D, then ≥ 20 sequential R2 requests; p95 ≤ 1 s.
/// Environment: WebApplicationFactory integration host with file-based SQLite (acceptable per PO-DEC-ITER01-3).
/// </summary>
public sealed class AvailabilityPerformanceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US003_AC5_search_over_50_rooms_returns_within_one_second_at_p95()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        await SeedFiftyRoomsWithBookingsAsync(factory);
        Assert.Equal(50, await factory.ScalarAsync("SELECT COUNT(*) FROM room_rooms"));
        Assert.Equal(200, await factory.ScalarAsync("SELECT COUNT(*) FROM booking_bookings"));

        var slots = new (int StartHour, int EndHour, int ExpectedRooms)[]
        {
            (9, 10, 50),  // free everywhere
            (10, 11, 0),  // booked everywhere
            (8, 10, 0),   // overlaps the 08–09 bookings
            (16, 17, 50),
        };
        var durations = new List<double>();
        for (var i = 0; i < 24; i++)
        {
            var (startHour, endHour, expected) = slots[i % slots.Length];
            var watch = Stopwatch.StartNew();
            using var response = await emma.AvailabilityAsync(Local(D, startHour), Local(D, endHour), 1);
            var body = await response.Content.ReadAsStringAsync(Ct);
            watch.Stop();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(expected, System.Text.Json.JsonDocument.Parse(body).RootElement.GetArrayLength());
            durations.Add(watch.Elapsed.TotalMilliseconds);
        }

        var sorted = durations.Order().ToList();
        var p95 = sorted[(int)Math.Ceiling(0.95 * sorted.Count) - 1];
        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture, $"US-003-AC5 R2 p95 = {p95:F1} ms over {sorted.Count} requests (max {sorted[^1]:F1} ms)"));
        Assert.True(p95 <= 1000, string.Create(CultureInfo.InvariantCulture, $"p95 {p95:F1} ms > 1000 ms"));
    }

    private static async Task SeedFiftyRoomsWithBookingsAsync(SpacePulseApiFactory factory)
    {
        await using var connection = new SqliteConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = connection.BeginTransaction();
        for (var i = 1; i <= 43; i++)
        {
            await using var room = connection.CreateCommand();
            room.Transaction = transaction;
            room.CommandText = "INSERT INTO room_rooms (RoomId, OrganizationId, Name, Capacity, Equipment) VALUES ($id, $org, $name, $capacity, '')";
            room.Parameters.AddWithValue("$id", string.Create(CultureInfo.InvariantCulture, $"perf-{i:00}"));
            room.Parameters.AddWithValue("$org", "5B0C3C1E-7D0A-4E57-9A3F-6A1D0C2E9B11");
            room.Parameters.AddWithValue("$name", string.Create(CultureInfo.InvariantCulture, $"Perf Room {i:00}"));
            room.Parameters.AddWithValue("$capacity", 2 + (i % 10));
            await room.ExecuteNonQueryAsync(Ct);
        }

        var roomIds = new List<string>();
        await using (var list = connection.CreateCommand())
        {
            list.Transaction = transaction;
            list.CommandText = "SELECT RoomId FROM room_rooms";
            await using var reader = await list.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                roomIds.Add(reader.GetString(0));
            }
        }

        foreach (var roomId in roomIds)
        {
            foreach (var hour in new[] { 8, 10, 12, 14 })
            {
                var bookingId = Guid.NewGuid().ToString("D").ToUpperInvariant();
                var userId = Guid.NewGuid().ToString("D").ToUpperInvariant();
                var start = Local(D, hour);
                await using var booking = connection.CreateCommand();
                booking.Transaction = transaction;
                booking.CommandText = """
                    INSERT INTO booking_bookings (Id, OrganizationId, RoomId, UserId, Title, Attendees, StartUtc, EndUtc, Status, CreatedAtUtc)
                    VALUES ($id, $org, $room, $user, NULL, 1, $start, $end, 'Confirmed', $created)
                    """;
                booking.Parameters.AddWithValue("$id", bookingId);
                booking.Parameters.AddWithValue("$org", "5B0C3C1E-7D0A-4E57-9A3F-6A1D0C2E9B11");
                booking.Parameters.AddWithValue("$room", roomId);
                booking.Parameters.AddWithValue("$user", userId);
                booking.Parameters.AddWithValue("$start", start.ToUnixTimeMilliseconds());
                booking.Parameters.AddWithValue("$end", start.AddHours(1).ToUnixTimeMilliseconds());
                booking.Parameters.AddWithValue("$created", Now.ToUnixTimeMilliseconds());
                await booking.ExecuteNonQueryAsync(Ct);
                for (var slot = start; slot < start.AddHours(1); slot = slot.AddMinutes(15))
                {
                    await using var claims = connection.CreateCommand();
                    claims.Transaction = transaction;
                    claims.CommandText = """
                        INSERT INTO booking_room_slot_claims (RoomId, SlotStartUtc, BookingId) VALUES ($room, $slot, $id);
                        INSERT INTO booking_user_slot_claims (UserId, SlotStartUtc, BookingId) VALUES ($user, $slot, $id);
                        """;
                    claims.Parameters.AddWithValue("$room", roomId);
                    claims.Parameters.AddWithValue("$user", userId);
                    claims.Parameters.AddWithValue("$slot", slot.ToUnixTimeMilliseconds());
                    claims.Parameters.AddWithValue("$id", bookingId);
                    await claims.ExecuteNonQueryAsync(Ct);
                }
            }
        }

        await transaction.CommitAsync(Ct);
    }
}
