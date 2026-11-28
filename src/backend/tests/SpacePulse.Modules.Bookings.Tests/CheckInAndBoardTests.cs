using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.EvaluatorHarness;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>
/// B5 decision order (design §4.5, SR-REL-04/08), presence handler (design §4.4, US-011-AC2), board read rule (design §4.6),
/// S1 timers (design §4.7), persisted window + events (design §1.2, §2.2), migration backfill.
/// </summary>
public sealed class CheckInAndBoardTests
{
    private static readonly Guid Emma = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();
    private static readonly Guid Felix = Guid.NewGuid();

    private static BookingCaller EmmaCaller => new(Emma, "Employee");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Booking Orion(BookingStatus status = BookingStatus.Confirmed) => new()
    {
        Id = Guid.NewGuid(),
        RoomId = "orion",
        UserId = Emma,
        StartUtc = D(10),
        EndUtc = D(11),
        Status = status,
        CheckInOpensAtUtc = D(9, 50),
        GraceExpiresAtUtc = D(10, 10),
    };

    // ---- B5 decision order (pure) ----

    [Fact]
    public void CheckIn_order_authorization_before_every_window_or_state_rule()
    {
        var zone = TestCalendar.Vienna;
        var booking = Orion();

        // SR-REL-04: other Employee and FacilityManager get 403 also outside the window (no time/state oracle).
        foreach (var caller in new[] { new BookingCaller(Ben, "Employee"), new BookingCaller(Felix, "FacilityManager") })
        {
            Assert.Equal("auth.forbidden", BookingCommands.DecideCheckIn(booking, caller, D(9, 45), zone).Error!.Code);
            Assert.Equal("auth.forbidden", BookingCommands.DecideCheckIn(booking, caller, D(9, 55), zone).Error!.Code);
            Assert.Equal("auth.forbidden", BookingCommands.DecideCheckIn(Orion(BookingStatus.AutoReleased), caller, D(10, 11), zone).Error!.Code);
        }
    }

    [Fact]
    public void CheckIn_order_and_exact_texts()
    {
        var zone = TestCalendar.Vienna;

        Assert.Equal((null, true), BookingCommands.DecideCheckIn(Orion(BookingStatus.CheckedIn), EmmaCaller, D(10, 30), zone));
        Assert.Equal("Booking was released", BookingCommands.DecideCheckIn(Orion(BookingStatus.AutoReleased), EmmaCaller, D(10, 11), zone).Error!.Detail);
        Assert.Equal("Booking was released", BookingCommands.DecideCheckIn(Orion(BookingStatus.ReleasedEarly), EmmaCaller, D(10, 5), zone).Error!.Detail);
        Assert.Equal("Booking was cancelled", BookingCommands.DecideCheckIn(Orion(BookingStatus.Cancelled), EmmaCaller, D(9, 55), zone).Error!.Detail);

        var ended = BookingCommands.DecideCheckIn(Orion(), EmmaCaller, D(11), zone).Error!;
        Assert.Equal(("booking.check-in-closed", "Check-in closed at 10:10", 409), (ended.Code, ended.Detail, ended.Status));

        var early = BookingCommands.DecideCheckIn(Orion(), EmmaCaller, D(9, 45), zone).Error!;
        Assert.Equal(("booking.check-in-not-open", "Check-in opens at 09:50", 409), (early.Code, early.Detail, early.Status));

        Assert.Equal((null, false), BookingCommands.DecideCheckIn(Orion(), EmmaCaller, D(9, 50), zone)); // inclusive
        Assert.Equal((null, false), BookingCommands.DecideCheckIn(Orion(), EmmaCaller, D(10, 10), zone)); // inclusive
        var late = BookingCommands.DecideCheckIn(Orion(), EmmaCaller, D(10, 10).AddMilliseconds(1), zone).Error!;
        Assert.Equal(("booking.check-in-closed", "Check-in closed at 10:10"), (late.Code, late.Detail));

        // V-16 / PO-DEC-ITER02-6: an evaluated (Unconfirmed) booking cannot be checked in late.
        var unconfirmed = Orion();
        unconfirmed.GhostClassification = GhostClassification.Unverified;
        unconfirmed.GhostEvaluatedAtUtc = D(10, 10, 5);
        Assert.Equal("Check-in closed at 10:10", BookingCommands.DecideCheckIn(unconfirmed, EmmaCaller, D(10, 10), zone).Error!.Detail);
    }

    [Fact]
    public async Task CheckIn_use_case_records_manual_check_in_once_and_publishes_one_event()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var (commands, _, db) = harness.Database.UseCases();
        await using var _ = db;

        harness.Database.Time.SetUtcNow(D(9, 55));
        var first = await commands.CheckInAsync(EmmaCaller, booking.BookingId.ToString(), Ct);
        harness.Database.Time.SetUtcNow(D(10, 2));
        var second = await commands.CheckInAsync(EmmaCaller, booking.BookingId.ToString(), Ct);

        Assert.Equal(new CheckInDto(D(9, 55), CheckInMethod.Manual), first.Value!.CheckIn);
        Assert.Equal(BookingStatus.CheckedIn, first.Value.Status);
        Assert.Equal(first.Value.CheckIn, second.Value!.CheckIn); // US-012-AC5: idempotent, no second record
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], harness.ReasonsFor(booking.BookingId));
    }

    [Fact]
    public async Task CheckIn_rejections_change_nothing()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var (commands, _, db) = harness.Database.UseCases();
        await using var _ = db;
        harness.Database.Time.SetUtcNow(D(9, 55));

        Assert.Equal(403, (await commands.CheckInAsync(new BookingCaller(Ben, "Employee"), booking.BookingId.ToString(), Ct)).Error!.Status);
        Assert.Equal(403, (await commands.CheckInAsync(new BookingCaller(Felix, "FacilityManager"), booking.BookingId.ToString(), Ct)).Error!.Status);
        Assert.Equal(404, (await commands.CheckInAsync(EmmaCaller, Guid.NewGuid().ToString(), Ct)).Error!.Status);
        Assert.Equal(404, (await commands.CheckInAsync(EmmaCaller, "not-a-guid", Ct)).Error!.Status);

        var current = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.Confirmed, (CheckInDto?)null), (current.Status, current.CheckIn));
        Assert.Equal([BookingChangeReason.Created], harness.ReasonsFor(booking.BookingId));
    }

    [Fact]
    public async Task Create_persists_the_window_and_later_timer_changes_do_not_move_it_and_cancel_publishes_an_event()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));

        Assert.Equal(new CheckInWindowDto(D(9, 50), D(10, 10)), booking.CheckInWindow);
        await using (var db = harness.Database.NewContext())
        {
            var row = await db.Bookings.AsNoTracking().SingleAsync(Ct);
            Assert.Equal((D(9, 50), D(10, 10)), (row.CheckInOpensAtUtc, row.GraceExpiresAtUtc));
        }

        // A policy with other timers (e.g. after a restart with demo settings) reads the persisted window.
        var demo = new BookingPolicy(TestCalendar.Default, Options.Create(new BookingTimerOptions { GracePeriodSeconds = 60, CheckInLeadSeconds = 60 }));
        await using (var db = harness.Database.NewContext())
        {
            var row = await db.Bookings.AsNoTracking().SingleAsync(Ct);
            Assert.Equal(new CheckInWindowDto(D(9, 50), D(10, 10)), BookingPolicy.Map(row, D(9)).CheckInWindow);
            Assert.Equal((D(9, 59), D(10, 1)), demo.CheckInWindowFor(D(10), D(9)));
        }

        var (commands, _, ctx) = harness.Database.UseCases();
        await using var _ = ctx;
        Assert.True((await commands.CancelAsync(EmmaCaller, booking.BookingId.ToString(), null, Ct)).IsSuccess);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.Cancelled], harness.ReasonsFor(booking.BookingId));
        var cancelled = harness.Events.BookingChanges[^1];
        Assert.Equal((Emma, BookingStatus.Cancelled), (cancelled.UserId, cancelled.Booking.Status));
    }

    // ---- Presence handler (design §4.4) ----

    private static PresenceCheckInHandler Handler(EvaluatorHarness harness, BookingsDbContext db) =>
        new(db, new BookingTransitions(db), harness.Events, harness.Database.Time, NullLogger<PresenceCheckInHandler>.Instance);

    private static RoomOccupancyUpdated Occupancy(string roomId, OccupancyState state, DateTimeOffset receivedAt) =>
        new(new RoomOccupancyDto(roomId, state, null, "SIMULATED", receivedAt, receivedAt), StateChanged: true);

    [Fact]
    public async Task US011_AC2_occupied_received_inside_the_window_checks_in_by_presence_immediately()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.Database.Time.SetUtcNow(D(10, 4));
        await using var db = harness.Database.NewContext();

        await Handler(harness, db).HandleAsync(Occupancy("orion", OccupancyState.Occupied, D(10, 4)), Ct);
        await Handler(harness, db).HandleAsync(Occupancy("orion", OccupancyState.Occupied, D(10, 6)), Ct); // repeat: no-op

        var current = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal(BookingStatus.CheckedIn, current.Status);
        Assert.Equal(new CheckInDto(D(10, 4), CheckInMethod.Presence), current.CheckIn);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], harness.ReasonsFor(booking.BookingId));
    }

    [Theory]
    [InlineData("orion", OccupancyState.Occupied, 9, 48, 0)] // US-011-AC5: presence before the window does not count
    [InlineData("orion", OccupancyState.Occupied, 10, 10, 1)] // after grace expiry (receive time, BR-011)
    [InlineData("orion", OccupancyState.Vacant, 10, 4, 0)]
    [InlineData("orion", OccupancyState.Unknown, 10, 4, 0)]
    [InlineData("vega", OccupancyState.Occupied, 10, 4, 0)] // other room
    public async Task Presence_outside_the_window_or_not_Occupied_changes_nothing(string roomId, OccupancyState state, int hour, int minute, int second)
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        await using var db = harness.Database.NewContext();

        await Handler(harness, db).HandleAsync(Occupancy(roomId, state, D(hour, minute, second)), Ct);

        Assert.Equal(BookingStatus.Confirmed, (await harness.GetAsync(Emma, booking.BookingId)).Status);
        Assert.Equal([BookingChangeReason.Created], harness.ReasonsFor(booking.BookingId));
    }

    [Theory]
    [InlineData(9, 50)]
    [InlineData(10, 10)]
    public async Task Presence_window_bounds_are_inclusive(int hour, int minute)
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        await using var db = harness.Database.NewContext();

        await Handler(harness, db).HandleAsync(Occupancy("orion", OccupancyState.Occupied, D(hour, minute)), Ct);

        Assert.Equal(BookingStatus.CheckedIn, (await harness.GetAsync(Emma, booking.BookingId)).Status);
    }

    [Fact]
    public async Task Presence_after_evaluation_never_changes_an_evaluated_booking()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.History.Summary = (room, from, to) => new OccupancyWindowSummary(room, from, to, true, 0.5, false, null, OccupancyState.Unknown, []);
        harness.Database.Time.SetUtcNow(D(10, 10));
        Assert.Equal(1, await harness.NewEvaluator(settleSeconds: 0).RunOnceAsync(Ct));
        await using var db = harness.Database.NewContext();

        // Residual race of risk R2: an Occupied receipt inside the window arrives after the evaluation.
        await Handler(harness, db).HandleAsync(Occupancy("orion", OccupancyState.Occupied, D(10, 9)), Ct);

        var current = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.Confirmed, GhostClassification.Unverified), (current.Status, current.Ghost!.Classification));
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.Unconfirmed], harness.ReasonsFor(booking.BookingId));
    }

    [Fact]
    public async Task Presence_handler_never_throws_into_the_ingestion_path()
    {
        await using var harness = await CreateAsync();
        var path = Path.Combine(Path.GetTempPath(), $"spacepulse-unmigrated-{Guid.NewGuid():N}.db");
        var builder = new DbContextOptionsBuilder<BookingsDbContext>().UseSqlite($"Data Source={path}");
        await using var broken = new BookingsDbContext(builder.Options); // no tables ⇒ every query fails

        await Handler(harness, broken).HandleAsync(Occupancy("orion", OccupancyState.Occupied, D(10, 4)), Ct);

        Assert.Empty(harness.Events.All);
        SqliteConnection.ClearAllPools();
        File.Delete(path);
    }

    // ---- Board read rule (design §4.6) ----

    [Fact]
    public async Task Board_now_reports_Free_Booked_CheckedIn_Unconfirmed_and_next_start_without_identity()
    {
        await using var harness = await CreateAsync();
        var orion = await harness.BookAsync(Emma, "orion", D(10), D(11));
        await harness.BookAsync(Emma, "orion", D(14), D(15)); // next today
        var vega = await harness.BookAsync(Ben, "vega", D(10), D(11));
        await harness.BookAsync(Felix, "lyra", D(12), D(13)); // only later today ⇒ Free with next
        await harness.BookAsync(Felix, "lyra", D(10).AddDays(1), D(11).AddDays(1)); // tomorrow ⇒ ignored
        await using var db = harness.Database.NewContext();
        var transitions = new BookingTransitions(db);
        Assert.True(await transitions.TryCheckInAsync(vega.BookingId, CheckInMethod.Manual, D(9, 55), Ct));
        var board = new BookingBoardQueries(db, TestCalendar.Default);

        var now = await board.GetNowAsync(D(10, 5), Ct);

        Assert.Equal(new RoomBookingNowDto("orion", BoardBookingNow.Booked, D(11), D(14), false), now["orion"]);
        Assert.Equal(new RoomBookingNowDto("vega", BoardBookingNow.CheckedIn, D(11), null, false), now["vega"]);
        Assert.Equal(new RoomBookingNowDto("lyra", BoardBookingNow.Free, null, D(12), false), now["lyra"]);
        Assert.Equal(3, now.Count);

        // Unverified ⇒ unconfirmed marker; AutoReleased ⇒ not active ⇒ absent/Free.
        Assert.True(await transitions.TryFlagUnverifiedAsync(orion.BookingId, D(10, 10, 5), 0.5, "LowCoverage", Ct));
        Assert.True((await board.GetNowAsync(D(10, 11), Ct))["orion"].Unconfirmed);
        await harness.BookAsync(Ben, "lyra", D(14), D(15));
        var lyra = (await board.GetNowAsync(D(10, 11), Ct))["lyra"];
        Assert.Equal(D(12), lyra.NextStartUtc);
    }

    [Fact]
    public async Task Board_auto_released_booking_is_Free()
    {
        await using var harness = await CreateAsync();
        var orion = await harness.BookAsync(Emma, "orion", D(10), D(11));
        await using var db = harness.Database.NewContext();
        Assert.True(await new BookingTransitions(db).TryAutoReleaseAsync(orion.BookingId, D(10, 10, 30), 1.0, Ct));

        var now = await new BookingBoardQueries(db, TestCalendar.Default).GetNowAsync(D(10, 11), Ct);

        Assert.False(now.ContainsKey("orion"));
    }

    [Fact]
    public void End_of_local_day_is_the_next_local_midnight()
    {
        Assert.Equal(TestCalendar.Local(2026, 12, 3, 0), BookingBoardQueries.EndOfLocalDay(D(23, 30), TestCalendar.Vienna));
        Assert.Equal(TestCalendar.Local(2026, 3, 30, 0), BookingBoardQueries.EndOfLocalDay(TestCalendar.Local(2026, 3, 29, 12), TestCalendar.Vienna)); // DST day
    }

    // ---- S1 (design §4.7) ----

    [Theory]
    [InlineData(600, 600, 30, new string[0])]
    [InlineData(600, 60, 30, new[] { "gracePeriodSeconds" })] // demo (US-011-AC7)
    [InlineData(300, 600, 120, new[] { "checkInLeadSeconds", "staleThresholdSeconds" })]
    public void Timers_report_effective_values_and_overrides(int lead, int grace, int stale, string[] overrides)
    {
        var query = new TimerSettingsQuery(
            Options.Create(new BookingTimerOptions { CheckInLeadSeconds = lead, GracePeriodSeconds = grace }),
            Options.Create(new OrganizationOptions()),
            new FakeOccupancySettings(stale));

        Assert.Equal(new TimersDto("Europe/Vienna", lead, grace, stale, overrides), query.Get() with { Overrides = overrides });
        Assert.Equal(overrides, query.Get().Overrides);
    }

    private sealed class FakeOccupancySettings(int stale) : IOccupancySettings
    {
        public int StaleThresholdSeconds => stale;

        public int DefaultStaleThresholdSeconds => 30;
    }

    // ---- Migration AddCheckInAndGhost (design §2.2) ----

    [Fact]
    public async Task Migration_backfills_the_window_of_existing_bookings_with_production_defaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"spacepulse-migration-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<BookingsDbContext>()
            .UseSqlite($"Data Source={path}", o => o.MigrationsHistoryTable(BookingsDbContext.MigrationsHistoryTable))
            .Options;
        try
        {
            await using (var db = new BookingsDbContext(options))
            {
                await db.GetService<IMigrator>().MigrateAsync("20261128063007_InitialBookings", Ct);
                var start = D(10).ToUnixTimeMilliseconds();
                var createdEarly = D(9).AddDays(-1).ToUnixTimeMilliseconds();
                var createdLate = D(10, 5).ToUnixTimeMilliseconds();
                await db.Database.ExecuteSqlAsync(
                    $"INSERT INTO booking_bookings (Id, OrganizationId, RoomId, UserId, Attendees, StartUtc, EndUtc, Status, CreatedAtUtc) VALUES ('A', 'O', 'orion', 'U', 2, {start}, {start + 3_600_000}, 'Confirmed', {createdEarly}), ('B', 'O', 'vega', 'U', 2, {start}, {start + 3_600_000}, 'Confirmed', {createdLate})",
                    Ct);
                await db.Database.MigrateAsync(Ct);
            }

            await using var check = new BookingsDbContext(options);
            var rows = await check.Bookings.AsNoTracking().OrderBy(b => b.RoomId).Select(b => new { b.RoomId, b.CheckInOpensAtUtc, b.GraceExpiresAtUtc }).ToListAsync(Ct);
            Assert.Equal(("orion", D(9, 50), D(10, 10)), (rows[0].RoomId, rows[0].CheckInOpensAtUtc, rows[0].GraceExpiresAtUtc));
            Assert.Equal(("vega", D(10, 5), D(10, 15)), (rows[1].RoomId, rows[1].CheckInOpensAtUtc, rows[1].GraceExpiresAtUtc));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
