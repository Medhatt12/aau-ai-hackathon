using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Identity.Contracts;
using SpacePulse.Modules.Rooms.Contracts;
using Xunit;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>Europe/Vienna calendar with the default bookable hours (07:00–22:00).</summary>
internal static class TestCalendar
{
    public static readonly TimeZoneInfo Vienna = Resolve();

    public static readonly BookingCalendar Default = new(Vienna, new TimeOnly(7, 0), new TimeOnly(22, 0));

    /// <summary>UTC instant of a Europe/Vienna wall-clock time.</summary>
    public static DateTimeOffset Local(int year, int month, int day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified), Vienna), TimeSpan.Zero);

    private static TimeZoneInfo Resolve() =>
        TimeZoneResolver.TryResolve("Europe/Vienna", out var zone) ? zone : throw new InvalidOperationException("Europe/Vienna not available");
}

/// <summary>Records every published integration event (thread-safe).</summary>
internal sealed class RecordingPublisher : IIntegrationEventPublisher
{
    private readonly ConcurrentQueue<object> events = new();

    public IReadOnlyList<object> All => events.ToArray();

    public IReadOnlyList<BookingChanged> BookingChanges => events.OfType<BookingChanged>().ToList();

    public Task PublishAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken)
        where TEvent : class
    {
        events.Enqueue(integrationEvent);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Migrated, file-based temp SQLite database for the Bookings context (never in-memory: different locking semantics,
/// design §2.6) plus the use cases wired with fakes for Rooms/Identity contracts.
/// </summary>
internal sealed class BookingsTestDatabase : IAsyncDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"spacepulse-bookings-{Guid.NewGuid():N}.db");

    private BookingsTestDatabase(FakeTimeProvider time) => Time = time;

    public FakeTimeProvider Time { get; }

    public string ConnectionString => $"Data Source={path};Default Timeout=5";

    public static async Task<BookingsTestDatabase> CreateAsync(DateTimeOffset now)
    {
        var database = new BookingsTestDatabase(new FakeTimeProvider(now));
        await using var db = database.NewContext();
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        return database;
    }

    public BookingsDbContext NewContext()
    {
        var builder = new DbContextOptionsBuilder<BookingsDbContext>();
        builder.UseModuleSqlite(ConnectionString, BookingsDbContext.MigrationsHistoryTable);
        return new BookingsDbContext(builder.Options);
    }

    /// <summary>Events published by the use cases created through <see cref="UseCases"/>.</summary>
    public RecordingPublisher Events { get; } = new();

    public (BookingCommands Commands, BookingQueries Queries, BookingsDbContext Db) UseCases()
    {
        var db = NewContext();
        var policy = new BookingPolicy(TestCalendar.Default, Options.Create(new BookingTimerOptions()));
        var rooms = new FakeRooms();
        return (
            new BookingCommands(db, rooms, policy, new BookingTransitions(db), Events, Time, NullLogger<BookingCommands>.Instance),
            new BookingQueries(db, rooms, new FakeUsers(), policy, Time),
            db);
    }

    public async ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        await Task.Yield();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(path + suffix);
            }
            catch (IOException)
            {
                // best effort temp cleanup
            }
        }
    }

    private sealed class FakeRooms : IRoomQueries
    {
        private static readonly RoomDto[] Rooms =
        [
            new("orion", "Orion", 6, ["display"]),
            new("vega", "Vega", 4, []),
            new("lyra", "Lyra", 12, []),
        ];

        public Task<IReadOnlyList<RoomDto>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RoomDto>>(Rooms);

        public Task<RoomDto?> FindAsync(string roomId, CancellationToken cancellationToken) =>
            Task.FromResult(Rooms.FirstOrDefault(r => r.RoomId == roomId));
    }

    private sealed class FakeUsers : IUserDirectory
    {
        public Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string>>(userIds.ToDictionary(id => id, _ => "User"));
    }
}
