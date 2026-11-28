using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Bookings.Jobs;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.TestCalendar;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>Controllable <see cref="IIngestionStatus"/> (BT-26).</summary>
internal sealed class FakeIngestionStatus : IIngestionStatus
{
    public DateTimeOffset? ListeningSinceUtc { get; set; }
}

/// <summary>Controllable <see cref="IOccupancyHistory"/>: one summary factory for every room; records the requested windows.</summary>
internal sealed class FakeHistory : IOccupancyHistory
{
    private readonly List<(string RoomId, DateTimeOffset From, DateTimeOffset To)> calls = [];
    private readonly Lock gate = new();

    /// <summary>Default: a verified-absence window (100 % known Vacant, no flags).</summary>
    public Func<string, DateTimeOffset, DateTimeOffset, OccupancyWindowSummary> Summary { get; set; } = Vacant;

    public IReadOnlyList<(string RoomId, DateTimeOffset From, DateTimeOffset To)> Calls
    {
        get
        {
            lock (gate)
            {
                return calls.ToList();
            }
        }
    }

    public static OccupancyWindowSummary Vacant(string roomId, DateTimeOffset from, DateTimeOffset to) =>
        new(roomId, from, to, HasSensor: true, KnownCoverage: 1.0, EverOccupied: false, null, OccupancyState.Vacant, []);

    public Task<OccupancyWindowSummary> GetWindowSummaryAsync(string roomId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (gate)
        {
            calls.Add((roomId, fromUtc, toUtc));
        }

        return Task.FromResult(Summary(roomId, fromUtc, toUtc));
    }
}

/// <summary>
/// Evaluator under test on a migrated temp database: real <see cref="BookingTransitions"/>, fake Occupancy contracts,
/// recording publisher, <c>FakeTimeProvider</c>. Bookings are created through the real B1 use case.
/// </summary>
internal sealed class EvaluatorHarness : IAsyncDisposable
{
    /// <summary>Tue 2026-12-01 09:00 Europe/Vienna — bookings for "D" (Wed 2026-12-02) are created at this time.</summary>
    public static readonly DateTimeOffset CreatedAt = Local(2026, 12, 1, 9);

    private readonly ServiceProvider provider;

    private EvaluatorHarness(BookingsTestDatabase database)
    {
        Database = database;
        var services = new ServiceCollection();
        services.AddScoped(_ => database.NewContext());
        services.AddScoped<BookingTransitions>();
        services.AddSingleton<IOccupancyHistory>(History);
        provider = services.BuildServiceProvider();
    }

    public BookingsTestDatabase Database { get; }

    public FakeHistory History { get; } = new();

    /// <summary>Listening since long before every test time (guard satisfied) unless a test changes it.</summary>
    public FakeIngestionStatus Ingestion { get; } = new() { ListeningSinceUtc = CreatedAt.AddDays(-1) };

    public RecordingPublisher Events => Database.Events;

    public static async Task<EvaluatorHarness> CreateAsync() => new(await BookingsTestDatabase.CreateAsync(CreatedAt));

    public static DateTimeOffset D(int hour, int minute = 0, int second = 0) => Local(2026, 12, 2, hour, minute).AddSeconds(second);

    public GhostBookingEvaluator NewEvaluator(int settleSeconds = 5) =>
        new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Ingestion,
            Events,
            Options.Create(new GhostEvaluatorOptions { GhostSettleSeconds = settleSeconds, GhostSweepIntervalSeconds = 1 }),
            Database.Time,
            NullLogger<GhostBookingEvaluator>.Instance);

    /// <summary>Creates a booking via B1 at the current fake time (asserts success).</summary>
    public async Task<BookingDto> BookAsync(Guid userId, string roomId, DateTimeOffset start, DateTimeOffset end)
    {
        var (commands, _, db) = Database.UseCases();
        await using var _ = db;
        var created = await commands.CreateAsync(
            new BookingCaller(userId, "Employee"),
            new CreateBookingRequest(roomId, Iso(start), Iso(end), 2, "Title"),
            TestContext.Current.CancellationToken);
        Assert.True(created.IsSuccess, created.Error?.Code);
        return created.Value!;
    }

    public async Task<BookingDto> GetAsync(Guid userId, Guid bookingId)
    {
        var (_, queries, db) = Database.UseCases();
        await using var _ = db;
        var result = await queries.GetAsync(new BookingCaller(userId, "Employee"), bookingId.ToString(), TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.Error?.Code);
        return result.Value!;
    }

    public IReadOnlyList<BookingChangeReason> ReasonsFor(Guid bookingId) =>
        Events.BookingChanges.Where(e => e.BookingId == bookingId).Select(e => e.Reason).ToList();

    public static string Iso(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);

    public async ValueTask DisposeAsync()
    {
        await provider.DisposeAsync();
        await Database.DisposeAsync();
    }
}
