using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using Xunit;

namespace SpacePulse.Api.Tests.Infrastructure;

/// <summary>Records every <see cref="BookingChanged"/> published by the host under test.</summary>
public sealed class BookingChangeRecorder : IIntegrationEventHandler<BookingChanged>
{
    private readonly ConcurrentQueue<BookingChanged> events = new();

    public IReadOnlyList<BookingChanged> Events => events.ToArray();

    public IReadOnlyList<BookingChangeReason> ReasonsFor(string bookingId) =>
        Events.Where(e => e.BookingId == Guid.Parse(bookingId)).Select(e => e.Reason).ToList();

    public Task HandleAsync(BookingChanged integrationEvent, CancellationToken cancellationToken)
    {
        events.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }

    /// <summary>Registers this instance as an additional handler.</summary>
    public void Register(IServiceCollection services) => services.AddSingleton<IIntegrationEventHandler<BookingChanged>>(this);
}

/// <summary>
/// Simulated room sensors for API tests: valid <c>mqtt:telemetry@v1</c> messages injected through
/// <see cref="IDeviceMessageSink"/> (design §1.4/§9), with the host clock moved to each send time first.
/// </summary>
internal sealed class DeviceFeed(SpacePulseApiFactory factory, TestClock clock)
{
    private readonly Dictionary<string, (Guid Boot, long Seq)> devices = new(StringComparer.Ordinal);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static string DeviceOf(string roomId) => $"sim-{roomId}-01";

    /// <summary>Sends one occupancy telemetry at the current clock time (or <paramref name="deviceTime"/>).</summary>
    public async Task<IngestionResult> SendAsync(string roomId, string state, DateTimeOffset? deviceTime = null, Guid? newBoot = null, long? seqOverride = null)
    {
        var (boot, seq) = devices.TryGetValue(roomId, out var current) ? current : (Guid.NewGuid(), 0L);
        if (newBoot is { } rebooted)
        {
            (boot, seq) = (rebooted, 0);
        }

        var sentSeq = seqOverride ?? seq + 1;
        if (seqOverride is null)
        {
            seq = sentSeq;
        }

        devices[roomId] = (boot, seq);
        var deviceId = DeviceOf(roomId);
        var payload = new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["messageId"] = Guid.NewGuid().ToString(),
            ["deviceId"] = deviceId,
            ["roomId"] = roomId,
            ["source"] = "simulated",
            ["softwareVersion"] = "sim-0.1.0+presence@sim",
            ["bootId"] = boot.ToString(),
            ["seq"] = sentSeq,
            ["deviceTime"] = BookingKit.Iso(deviceTime ?? clock.GetUtcNow()),
            ["timeSynced"] = true,
            ["occupancy"] = new JsonObject { ["state"] = state, ["confidence"] = 0.9 },
        };
        var sink = factory.Services.GetRequiredService<IDeviceMessageSink>();
        return await sink.HandleAsync(
            new DeviceMessage($"spacepulse/v1/aau/devices/{deviceId}/telemetry", Encoding.UTF8.GetBytes(payload.ToJsonString())),
            Ct);
    }

    /// <summary>Moves the clock to <paramref name="at"/> and sends.</summary>
    public Task<IngestionResult> SendAtAsync(DateTimeOffset at, string roomId, string state)
    {
        clock.Set(at);
        return SendAsync(roomId, state);
    }

    /// <summary>Sends <paramref name="state"/> every <paramref name="step"/> from <paramref name="from"/> to <paramref name="to"/> (inclusive).</summary>
    public async Task SeriesAsync(string roomId, string state, DateTimeOffset from, DateTimeOffset to, TimeSpan step, Func<DateTimeOffset, Task>? before = null)
    {
        for (var t = from; t <= to; t += step)
        {
            if (before is not null)
            {
                await before(t);
            }

            var result = await SendAtAsync(t, roomId, state);
            Assert.True(result.Accepted, result.RejectReason);
        }
    }
}

/// <summary>Helpers for the check-in / ghost-release API tests.</summary>
internal static class GhostKit
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static SpacePulseApiFactory EvaluatorHost(TestClock clock, BookingChangeRecorder? recorder = null, IReadOnlyDictionary<string, string?>? settings = null, string? databasePath = null, bool keepDatabase = false, Action<IServiceCollection>? configure = null) =>
        new()
        {
            Time = clock,
            GhostEvaluator = true,
            Settings = settings ?? new Dictionary<string, string?>(),
            DatabasePath = databasePath ?? SpacePulseApiFactory.NewTempDatabasePath(),
            KeepDatabase = keepDatabase,
            ConfigureServices = services =>
            {
                recorder?.Register(services);
                configure?.Invoke(services);
            },
        };

    public static async Task<JsonElement> GetBookingAsync(this HttpClient client, string bookingId)
    {
        using var response = await client.GetAsync($"/api/v1/bookings/{bookingId}", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    public static Task<HttpResponseMessage> CheckInAsync(this HttpClient client, string bookingId, object? body = null) =>
        client.SendAsync(HttpTestExtensions.JsonPost($"/api/v1/bookings/{bookingId}/check-in", body ?? new { }), Ct);

    public static string Status(this JsonElement booking) => booking.GetProperty("status").GetString()!;

    public static DateTimeOffset Time(this JsonElement element, string property) =>
        DateTimeOffset.Parse(element.GetProperty(property).GetString()!, CultureInfo.InvariantCulture);

    public static List<string> Flags(this JsonElement booking) =>
        booking.GetProperty("flags").EnumerateArray().Select(f => f.GetString()!).ToList();

    /// <summary>Polls B3 until <paramref name="predicate"/> holds (evaluator ticks every 1 s of real time).</summary>
    public static async Task<JsonElement> WaitForBookingAsync(this HttpClient client, string bookingId, Func<JsonElement, bool> predicate, int timeoutSeconds = 15)
    {
        var stopwatch = Stopwatch.StartNew();
        while (true)
        {
            var booking = await client.GetBookingAsync(bookingId);
            if (predicate(booking))
            {
                return booking;
            }

            if (stopwatch.Elapsed > TimeSpan.FromSeconds(timeoutSeconds))
            {
                Assert.Fail($"Booking {bookingId} did not reach the expected state within {timeoutSeconds} s: {booking}");
            }

            await Task.Delay(100, Ct);
        }
    }

    /// <summary>Lets the evaluator run a few real ticks (to prove that it does <b>not</b> decide).</summary>
    public static Task LetEvaluatorTickAsync(int ticks = 3) => Task.Delay(TimeSpan.FromMilliseconds((ticks * 1000) + 300), Ct);

    public static async Task<string?> TextAsync(this SpacePulseApiFactory factory, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqliteConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return await command.ExecuteScalarAsync(Ct) as string;
    }

    /// <summary>Persisted <c>GhostReasons</c> of a booking (audit column, never on the wire).</summary>
    public static Task<string?> GhostReasonsAsync(this SpacePulseApiFactory factory, string bookingId) =>
        factory.TextAsync("SELECT GhostReasons FROM booking_bookings WHERE Id = $id COLLATE NOCASE", ("$id", bookingId.ToUpperInvariant()));
}
