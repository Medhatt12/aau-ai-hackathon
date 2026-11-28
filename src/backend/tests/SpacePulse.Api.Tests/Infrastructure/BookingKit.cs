using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Xunit;

namespace SpacePulse.Api.Tests.Infrastructure;

/// <summary>Settable test clock (may move backwards between tests; FakeTimeProvider cannot).</summary>
public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
    private long ticks = start.UtcTicks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref ticks), TimeSpan.Zero);

    public void Set(DateTimeOffset now) => Interlocked.Exchange(ref ticks, now.UtcTicks);

    public void Advance(TimeSpan delta) => Interlocked.Add(ref ticks, delta.Ticks);
}

/// <summary>
/// Shared host for booking API tests: file-based temp SQLite (never in-memory, design §2.6), controllable clock fixed
/// at <see cref="BookingKit.Now"/> (Tue 2026-12-01 09:00 Europe/Vienna). Test classes call <see cref="ResetAsync"/>
/// before each test so per-user limits and claims never leak between tests.
/// </summary>
public sealed class BookingHostFixture : IDisposable
{
    public BookingHostFixture()
    {
        Clock = new TestClock(BookingKit.Now);
        Factory = new SpacePulseApiFactory { Time = Clock };
    }

    public TestClock Clock { get; }

    public SpacePulseApiFactory Factory { get; }

    public async ValueTask ResetAsync()
    {
        Clock.Set(BookingKit.Now);
        _ = Factory.Server; // ensure the host (and its migrations) started
        await using var connection = new SqliteConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM booking_room_slot_claims; DELETE FROM booking_user_slot_claims; DELETE FROM booking_bookings;";
        await command.ExecuteNonQueryAsync();
    }

    public void Dispose() => Factory.Dispose();
}

/// <summary>Booking API helpers: local (Europe/Vienna) → UTC conversion, requests, ProblemDetails assertions.</summary>
public static class BookingKit
{
    /// <summary>Tuesday 2026-12-01 08:00Z = 09:00 Europe/Vienna (CET, UTC+1).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>"D": a working day within the horizon (Wednesday 2026-12-02).</summary>
    public static readonly DateOnly D = new(2026, 12, 2);

    public static readonly TimeZoneInfo Vienna = ResolveVienna();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>UTC instant of a local Europe/Vienna wall-clock time.</summary>
    public static DateTimeOffset Local(DateOnly date, int hour, int minute = 0)
    {
        var local = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, Vienna), TimeSpan.Zero);
    }

    public static string Iso(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static async Task<HttpClient> SignInAsync(this SpacePulseApiFactory factory, SpacePulseApiFactory.TestUser user)
    {
        var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(user);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    public static Task<HttpResponseMessage> CreateBookingAsync(
        this HttpClient client, string roomId, DateTimeOffset start, DateTimeOffset end, int attendees = 2, string? title = null) =>
        client.SendAsync(
            HttpTestExtensions.JsonPost("/api/v1/bookings", new { roomId, startUtc = Iso(start), endUtc = Iso(end), attendees, title }),
            Ct);

    public static Task<HttpResponseMessage> CreateBookingRawAsync(this HttpClient client, object body) =>
        client.SendAsync(HttpTestExtensions.JsonPost("/api/v1/bookings", body), Ct);

    /// <summary>Creates a booking and returns its JSON (asserts 201).</summary>
    public static async Task<JsonElement> BookAsync(
        this HttpClient client, string roomId, DateTimeOffset start, DateTimeOffset end, int attendees = 2, string? title = null)
    {
        using var response = await client.CreateBookingAsync(roomId, start, end, attendees, title);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"Expected 201, got {(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    public static Task<HttpResponseMessage> CancelBookingAsync(this HttpClient client, string bookingId, string? reason = null) =>
        client.SendAsync(
            HttpTestExtensions.JsonPost($"/api/v1/bookings/{bookingId}/cancel", reason is null ? new { } : new { reason }),
            Ct);

    public static Task<HttpResponseMessage> AvailabilityAsync(this HttpClient client, DateTimeOffset start, DateTimeOffset end, int attendees) =>
        client.GetAsync($"/api/v1/rooms/availability?startUtc={Iso(start)}&endUtc={Iso(end)}&attendees={attendees}", Ct);

    public static Task<HttpResponseMessage> ScheduleAsync(this HttpClient client, string roomId, DateTimeOffset from, DateTimeOffset to) =>
        client.GetAsync($"/api/v1/rooms/{Uri.EscapeDataString(roomId)}/schedule?fromUtc={Iso(from)}&toUtc={Iso(to)}", Ct);

    public static async Task<List<JsonElement>> MineAsync(this HttpClient client, string query = "")
    {
        using var response = await client.GetAsync("/api/v1/bookings/mine" + query, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync()).EnumerateArray().ToList();
    }

    public static async Task<List<string>> AvailableRoomIdsAsync(this HttpClient client, DateTimeOffset start, DateTimeOffset end, int attendees)
    {
        using var response = await client.AvailabilityAsync(start, end, attendees);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.ReadJsonAsync()).EnumerateArray().Select(r => r.GetProperty("roomId").GetString()!).ToList();
    }

    /// <summary>Asserts a rest-api-v1 §3 problem: status, code, type, title and (if given) the exact detail.</summary>
    public static async Task<JsonElement> AssertProblemAsync(this HttpResponseMessage response, HttpStatusCode status, string code, string? detail = null)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement.Clone();
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.Equal("https://spacepulse.local/problems/" + code, problem.GetProperty("type").GetString());
        Assert.Equal((int)status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("title").GetString()));
        if (detail is not null)
        {
            Assert.Equal(detail, problem.GetProperty("detail").GetString());
        }

        return problem;
    }

    public static string Id(this JsonElement booking) => booking.GetProperty("bookingId").GetString()!;

    public static async Task<long> ScalarAsync(this SpacePulseApiFactory factory, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqliteConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct), CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolveVienna()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
        }
    }
}
