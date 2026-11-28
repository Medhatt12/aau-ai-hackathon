using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.TestCalendar;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>
/// BT-02 / SR-BKG-10 (DB-level uniqueness of slot claims and backstop mapping), SR-BKG-02 (object-level check in the
/// application layer, no HTTP), SR-BKG-03 order, SR-BKG-08 (random UUIDv4 ids), SR-BKG-16 (no sensitive-data logging).
/// </summary>
public sealed class BookingPersistenceAndUseCaseTests
{
    private static readonly DateTimeOffset Now = Local(2026, 12, 1, 9);
    private static readonly Guid Emma = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly Guid Felix = Guid.NewGuid();

    private static BookingCaller EmmaCaller => new(Emma, "Employee");

    private static BookingCaller BenCaller => new(Ben, "Employee");

    private static BookingCaller FelixCaller => new(Felix, "FacilityManager");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("booking_room_slot_claims", "RoomId", "'orion'")]
    [InlineData("booking_user_slot_claims", "UserId", "'6F9619FF-8B86-4D11-B42D-00C04FC964FF'")]
    public async Task SlotClaim_RawOverlappingInsert_ThrowsUniqueViolation(string table, string keyColumn, string keyValue)
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        var (commands, _, db) = database.UseCases();
        await using var _ = db;
        var booking = await commands.CreateAsync(EmmaCaller, Request("orion", 10, 11), Ct);
        Assert.True(booking.IsSuccess);

        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        var slot = Local(2026, 12, 2, 10).ToUnixTimeMilliseconds();
        var bookingId = booking.Value!.BookingId.ToString("D").ToUpperInvariant();
        command.CommandText = $"INSERT INTO {table} ({keyColumn}, SlotStartUtc, BookingId) VALUES ({keyValue}, {slot}, '{bookingId}'); " +
                              $"INSERT INTO {table} ({keyColumn}, SlotStartUtc, BookingId) VALUES ({keyValue}, {slot}, '{bookingId}');";

        var error = await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync(Ct));

        Assert.Equal(19, error.SqliteErrorCode);
        Assert.True(error.SqliteExtendedErrorCode is 1555 or 2067, $"extended code {error.SqliteExtendedErrorCode}");
        Assert.True(SlotClaimConflict.TryMap(error, out var kind));
        Assert.Equal(table == "booking_room_slot_claims" ? SlotClaimConflictKind.Room : SlotClaimConflictKind.User, kind);
    }

    [Fact]
    public async Task Claim_collision_through_ef_maps_to_conflict_and_other_errors_do_not()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        await using var db = database.NewContext();
        var booking = new Booking
        {
            Id = Guid.NewGuid(),
            RoomId = "orion",
            UserId = Emma,
            StartUtc = Local(2026, 12, 2, 10),
            EndUtc = Local(2026, 12, 2, 11),
            Status = BookingStatus.Confirmed,
            Attendees = 1,
            CreatedAtUtc = Now,
        };
        db.Bookings.Add(booking);
        db.RoomClaims.Add(new RoomSlotClaim { RoomId = "orion", SlotStartUtc = booking.StartUtc, BookingId = booking.Id });
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        db.RoomClaims.Add(new RoomSlotClaim { RoomId = "orion", SlotStartUtc = booking.StartUtc, BookingId = booking.Id });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        db.ChangeTracker.Clear();

        Assert.True(SlotClaimConflict.TryMap(error, out var kind));
        Assert.Equal(SlotClaimConflictKind.Room, kind);

        // A foreign-key violation (claim of an unknown booking) is not a claim conflict → would propagate as 500.
        db.UserClaims.Add(new UserSlotClaim { UserId = Emma, SlotStartUtc = booking.StartUtc, BookingId = Guid.NewGuid() });
        var foreignKey = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        Assert.False(SlotClaimConflict.TryMap(foreignKey, out _));
    }

    [Fact]
    public async Task Create_and_cancel_keep_invariant_I8_claims_exist_iff_active()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        var (commands, _, db) = database.UseCases();
        await using var _ = db;

        var created = await commands.CreateAsync(EmmaCaller, Request("orion", 10, 14), Ct);
        Assert.True(created.IsSuccess);
        Assert.Equal(16, await db.RoomClaims.CountAsync(c => c.BookingId == created.Value!.BookingId, Ct));
        Assert.Equal(16, await db.UserClaims.CountAsync(c => c.BookingId == created.Value!.BookingId, Ct));

        var cancelled = await commands.CancelAsync(EmmaCaller, created.Value!.BookingId.ToString(), null, Ct);
        Assert.Equal(BookingStatus.Cancelled, cancelled.Value!.Status);
        Assert.Equal(0, await db.RoomClaims.CountAsync(Ct));
        Assert.Equal(0, await db.UserClaims.CountAsync(Ct));
    }

    [Fact]
    public async Task GetBooking_object_level_check_lives_in_the_use_case()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        var (commands, queries, db) = database.UseCases();
        await using var _ = db;
        var id = (await commands.CreateAsync(EmmaCaller, Request("orion", 10, 11), Ct)).Value!.BookingId.ToString();

        var asOther = await queries.GetAsync(BenCaller, id, Ct);
        var asUnknown = await queries.GetAsync(BenCaller, Guid.NewGuid().ToString(), Ct);
        var asOwner = await queries.GetAsync(EmmaCaller, id, Ct);
        var asFm = await queries.GetAsync(FelixCaller, id, Ct);

        Assert.Equal(asUnknown.Error, asOther.Error);
        Assert.Equal(404, asOther.Error!.Status);
        Assert.True(asOwner.IsSuccess);
        Assert.True(asFm.IsSuccess);
    }

    [Fact]
    public async Task Cancel_use_case_checks_authorization_before_reason_and_state()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        var (commands, _, db) = database.UseCases();
        await using var _ = db;
        var id = (await commands.CreateAsync(EmmaCaller, Request("orion", 10, 11), Ct)).Value!.BookingId.ToString();
        database.Time.SetUtcNow(Local(2026, 12, 2, 10, 30)); // started

        var asOther = await commands.CancelAsync(BenCaller, id, null, Ct);
        var asFmNoReason = await commands.CancelAsync(FelixCaller, id, new CancelBookingRequest(" "), Ct);
        var asOwner = await commands.CancelAsync(EmmaCaller, id, null, Ct);

        Assert.Equal("auth.forbidden", asOther.Error!.Code);
        Assert.Equal("booking.cancel-reason-required", asFmNoReason.Error!.Code);
        Assert.Equal("Booking has already started", asOwner.Error!.Detail);
        Assert.Equal(BookingStatus.Confirmed, (await db.Bookings.AsNoTracking().SingleAsync(Ct)).Status);
    }

    [Fact]
    public void Decide_cancel_follows_the_design_order()
    {
        var booking = new Booking { UserId = Emma, StartUtc = Now.AddHours(2), EndUtc = Now.AddHours(3), Status = BookingStatus.Confirmed };

        Assert.Equal("auth.forbidden", BookingCommands.DecideCancel(booking, BenCaller, "reason", Now).Error!.Code);
        Assert.Equal("booking.cancel-reason-required", BookingCommands.DecideCancel(booking, FelixCaller, null, Now).Error!.Code);
        Assert.Equal((null, false), BookingCommands.DecideCancel(booking, FelixCaller, "Room maintenance", Now));
        Assert.Equal((null, false), BookingCommands.DecideCancel(booking, EmmaCaller, null, Now));

        booking.Status = BookingStatus.CheckedIn;
        Assert.Equal("Booking can no longer be cancelled", BookingCommands.DecideCancel(booking, EmmaCaller, null, Now).Error!.Detail);

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledByUserId = Emma;
        Assert.Equal((null, true), BookingCommands.DecideCancel(booking, EmmaCaller, null, Now));
        Assert.Equal("Booking is already cancelled", BookingCommands.DecideCancel(booking, FelixCaller, "x", Now).Error!.Detail);
    }

    [Fact]
    public async Task BookingId_IsRandomVersion4()
    {
        await using var database = await BookingsTestDatabase.CreateAsync(Now);
        var (commands, _, db) = database.UseCases();
        await using var _ = db;
        var ids = new List<Guid>();
        for (var i = 0; i < 50; i++)
        {
            var created = await commands.CreateAsync(EmmaCaller, Request("orion", 10, 11), Ct);
            Assert.True(created.IsSuccess, created.Error?.Code);
            ids.Add(created.Value!.BookingId);
            Assert.True((await commands.CancelAsync(EmmaCaller, created.Value.BookingId.ToString(), null, Ct)).IsSuccess);
        }

        Assert.All(ids, id => Assert.Equal('4', id.ToString("D")[14]));
        Assert.Equal(50, ids.Distinct().Count());
        var text = ids.Select(id => id.ToString("D")).ToList();
        Assert.NotEqual(text.Order(StringComparer.Ordinal).ToList(), text);
    }

    [Fact]
    public void BookingsDbContext_SensitiveDataLogging_Disabled()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:SpacePulse"] = "Data Source=unused.db" })
            .Build();
        var services = new ServiceCollection().AddLogging().AddBookingsModule(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();
        var core = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>();

        Assert.False(core?.IsSensitiveDataLoggingEnabled ?? false);
        Assert.False(core?.DetailedErrorsEnabled ?? false);
    }

    [Fact]
    public async Task Bookings_connections_use_a_native_busy_timeout_of_five_seconds()
    {
        var path = Path.Combine(Path.GetTempPath(), $"spacepulse-busy-{Guid.NewGuid():N}.db");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:SpacePulse"] = $"Data Source={path}" })
            .Build();
        var services = new ServiceCollection().AddLogging().AddBookingsModule(configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingsDbContext>();

        await db.Database.OpenConnectionAsync(Ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "PRAGMA busy_timeout;";
        var timeout = Convert.ToInt32(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
        await db.Database.CloseConnectionAsync();
        SqliteConnection.ClearAllPools();
        File.Delete(path);

        Assert.Equal(SqliteBusyTimeoutInterceptor.BusyTimeoutMilliseconds, timeout);
    }

    private static CreateBookingRequest Request(string roomId, int startHour, int endHour) =>
        new(roomId, Iso(Local(2026, 12, 2, startHour)), Iso(Local(2026, 12, 2, endHour)), 2, "Title");

    private static string Iso(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
}
