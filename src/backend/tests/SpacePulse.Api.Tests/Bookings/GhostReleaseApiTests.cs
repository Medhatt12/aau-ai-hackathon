using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.Api.Tests.Infrastructure;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>
/// US-011 end to end (design §4, ADR-0010): device traffic through <c>IDeviceMessageSink</c> → Occupancy evidence → Bookings
/// evaluator (real hosted service, 1 s tick) on a settable clock. Production timers (lead = grace = 600 s, stale 30 s, V-15).
/// Example booking: Orion 10:00–11:00 on D (window 09:50–10:10), created the day before.
/// </summary>
public sealed class GhostReleaseApiTests
{
    private const int Rounds = 5;

    private static readonly TimeSpan Every5s = TimeSpan.FromSeconds(5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset At(int hour, int minute, int second = 0) => Local(D, hour, minute).AddSeconds(second);

    [Fact]
    public async Task US011_AC1_AC5_known_vacant_window_is_auto_released_as_verified_ghost_within_60s()
    {
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = GhostKit.EvaluatorHost(clock, events);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();

        // AC5: Occupied received until 09:48 (previous meeting), Vacant afterwards every 5 s (AC1: known Vacant 09:50–10:10).
        await feed.SeriesAsync("orion", "occupied", At(9, 46), At(9, 48), Every5s);
        await feed.SeriesAsync("orion", "vacant", At(9, 48, 5), At(10, 10), Every5s);
        Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status());

        clock.Set(At(10, 10, 2));
        var stopwatch = Stopwatch.StartNew();
        var released = await emma.WaitForBookingAsync(id, b => b.Status() != "Confirmed");
        stopwatch.Stop();

        Assert.Equal("AutoReleased", released.Status());
        var ghost = released.GetProperty("ghost");
        Assert.Equal("Verified", ghost.GetProperty("classification").GetString());
        var releasedAt = ghost.Time("evaluatedAtUtc");
        Assert.Equal(releasedAt, released.Time("effectiveEndUtc")); // effective end = release time
        Assert.InRange(releasedAt - At(10, 10), TimeSpan.Zero, TimeSpan.FromSeconds(60)); // BR-013
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(60), $"real latency {stopwatch.Elapsed}");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, released.GetProperty("checkIn").ValueKind);
        Assert.Empty(released.Flags());
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], events.ReasonsFor(id));

        // Board read rule: Orion is Free (not active any more).
        using (var scope = factory.Services.CreateScope())
        {
            var board = await scope.ServiceProvider.GetRequiredService<IBookingBoardQueries>().GetNowAsync(clock.GetUtcNow(), Ct);
            Assert.False(board.ContainsKey("orion"));
        }

        // US-012-AC2 (second part): check-in at 10:11 after the release.
        clock.Set(At(10, 11));
        using var late = await emma.CheckInAsync(id);
        await late.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking was released");

        // SR-REL-06: exactly one outcome audit line with ids and codes.
        Assert.Single(factory.Logs.Entries, e => e.Contains($"Booking {id} room orion → AutoReleased", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task US011_AC4_released_room_is_available_from_the_current_slot_and_Ben_can_book_it()
    {
        // US-011-AC4 / BT-18 / SR-REL-02 Release_FreesSlot_RebookSucceeds / SR-REL-09 (R3 omits the released booking)
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        Assert.DoesNotContain("orion", await ben.AvailableRoomIdsAsync(At(10, 15), At(11, 0), 2));
        await feed.SeriesAsync("orion", "vacant", At(9, 49), At(10, 10, 30), Every5s);

        await emma.WaitForBookingAsync(id, b => b.Status() == "AutoReleased"); // clock at 10:10:30

        Assert.Contains("orion", await ben.AvailableRoomIdsAsync(At(10, 15), At(11, 0), 2));
        var bensId = (await ben.BookAsync("orion", At(10, 15), At(11, 0))).Id();
        using var schedule = await ben.ScheduleAsync("orion", At(0, 0), At(23, 0));
        var items = (await schedule.ReadJsonAsync()).EnumerateArray().ToList();
        Assert.Equal(bensId, Assert.Single(items).GetProperty("bookingId").GetString());
    }

    [Fact]
    public async Task US011_AC2_Occupied_received_at_1004_checks_in_by_presence_immediately_and_is_never_released()
    {
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = GhostKit.EvaluatorHost(clock, events);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 3, 55), Every5s);

        await feed.SendAtAsync(At(10, 4), "orion", "occupied");
        var checkedIn = await emma.GetBookingAsync(id); // no evaluator tick needed: live handler

        Assert.Equal("CheckedIn", checkedIn.Status());
        Assert.Equal("Presence", checkedIn.GetProperty("checkIn").GetProperty("method").GetString());
        Assert.Equal(At(10, 4), checkedIn.GetProperty("checkIn").Time("atUtc"));

        await feed.SeriesAsync("orion", "vacant", At(10, 4, 5), At(10, 10), Every5s);
        clock.Set(At(10, 10, 30));
        await GhostKit.LetEvaluatorTickAsync();
        var after = await emma.GetBookingAsync(id);
        Assert.Equal("CheckedIn", after.Status());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, after.GetProperty("ghost").ValueKind);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], events.ReasonsFor(id));
    }

    [Fact]
    public async Task US011_AC2_catch_up_when_the_live_event_is_lost_the_evaluator_checks_in_from_the_persisted_log()
    {
        // D7: correctness never depends on event delivery — live handler removed, evaluator recomputes presence.
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = GhostKit.EvaluatorHost(clock, events, configure: RemovePresenceHandler);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 3, 55), Every5s);
        await feed.SendAtAsync(At(10, 4), "orion", "occupied");
        Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status());
        await feed.SeriesAsync("orion", "vacant", At(10, 4, 5), At(10, 10), Every5s);

        clock.Set(At(10, 10, 2));
        var checkedIn = await emma.WaitForBookingAsync(id, b => b.Status() != "Confirmed");

        Assert.Equal("CheckedIn", checkedIn.Status());
        Assert.Equal("Presence", checkedIn.GetProperty("checkIn").GetProperty("method").GetString());
        Assert.Equal(At(10, 4), checkedIn.GetProperty("checkIn").Time("atUtc"));
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], events.ReasonsFor(id));
    }

    [Fact]
    public async Task US011_AC3_Unknown_at_1010_is_not_released_flagged_for_booker_FM_and_board_and_no_late_check_in()
    {
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = GhostKit.EvaluatorHost(clock, events);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 5), Every5s); // then silence ⇒ Unknown/Stale at 10:10

        clock.Set(At(10, 10, 2));
        var flagged = await emma.WaitForBookingAsync(id, b => b.Flags().Count > 0);

        Assert.Equal("Confirmed", flagged.Status());
        Assert.Equal(["UnconfirmedSensorUnknown"], flagged.Flags());
        Assert.Equal("Unverified", flagged.GetProperty("ghost").GetProperty("classification").GetString());
        Assert.Contains("UnknownAtGraceExpiry", (await factory.GhostReasonsAsync(id))!.Split(','));
        Assert.Equal(["UnconfirmedSensorUnknown"], (await felix.GetBookingAsync(id)).Flags()); // FM sees it (V-16)
        using (var scope = factory.Services.CreateScope())
        {
            var orion = (await scope.ServiceProvider.GetRequiredService<IBookingBoardQueries>().GetNowAsync(clock.GetUtcNow(), Ct))["orion"];
            Assert.Equal(new RoomBookingNowDto("orion", BoardBookingNow.Booked, At(11, 0), null, Unconfirmed: true), orion);
        }

        // Stays active (claims kept), no re-evaluation, no late check-in (PO-DEC-ITER02-6, V-16).
        Assert.DoesNotContain("orion", await ben.AvailableRoomIdsAsync(At(10, 15), At(11, 0), 2));
        clock.Set(At(10, 11));
        using var late = await emma.CheckInAsync(id);
        await late.AssertProblemAsync(HttpStatusCode.Conflict, "booking.check-in-closed", "Check-in closed at 10:10");
        await feed.SeriesAsync("orion", "vacant", At(10, 11, 5), At(10, 12), Every5s);
        await GhostKit.LetEvaluatorTickAsync(2);
        var still = await emma.GetBookingAsync(id);
        Assert.Equal(("Confirmed", flagged.GetProperty("ghost").GetProperty("evaluatedAtUtc").GetString()), (still.Status(), still.GetProperty("ghost").GetProperty("evaluatedAtUtc").GetString()));
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.Unconfirmed], events.ReasonsFor(id));
    }

    [Fact]
    public async Task US011_AC6_booking_created_at_1005_for_1000_has_window_1005_to_1015_and_is_not_released_before_1015()
    {
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        clock.Set(At(10, 5));
        var booking = await emma.BookAsync("orion", At(10, 0), At(11, 0));
        var id = booking.Id();

        var window = booking.GetProperty("checkInWindow");
        Assert.Equal((At(10, 5), At(10, 15)), (window.Time("opensAtUtc"), window.Time("graceExpiresAtUtc")));
        await feed.SeriesAsync("orion", "vacant", At(10, 5), At(10, 14, 55), Every5s);
        clock.Set(At(10, 14, 59));
        await GhostKit.LetEvaluatorTickAsync(2);
        Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status());

        await feed.SendAtAsync(At(10, 15), "orion", "vacant");
        clock.Set(At(10, 15, 2));
        Assert.Equal("AutoReleased", (await emma.WaitForBookingAsync(id, b => b.Status() != "Confirmed")).Status());
    }

    [Theory]
    [InlineData("ClockSkew")]
    [InlineData("OutOfOrder")]
    [InlineData("Reboot")]
    public async Task US011_AC9_quality_flag_in_an_otherwise_vacant_window_is_Unverified_and_not_released(string variant)
    {
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();

        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 10), Every5s, async t =>
        {
            if (variant == "Reboot" && t == At(10, 2))
            {
                clock.Set(t.AddSeconds(-2)); // device reboots at 10:02 (new bootId, seq restarts)
                Assert.True((await feed.SendAsync("orion", "vacant", newBoot: Guid.NewGuid())).Accepted);
            }
            else if (variant == "ClockSkew" && t == At(10, 3))
            {
                clock.Set(t.AddSeconds(-2));
                Assert.True((await feed.SendAsync("orion", "vacant", deviceTime: t.AddSeconds(-12))).Accepted); // 10 s skew
            }
            else if (variant == "OutOfOrder" && t == At(10, 5))
            {
                clock.Set(t.AddSeconds(-2));
                Assert.Equal("out_of_order", (await feed.SendAsync("orion", "vacant", seqOverride: 1)).RejectReason);
            }
        });

        clock.Set(At(10, 10, 2));
        var flagged = await emma.WaitForBookingAsync(id, b => b.GetProperty("ghost").ValueKind != System.Text.Json.JsonValueKind.Null);

        Assert.Equal(("Confirmed", "Unverified"), (flagged.Status(), flagged.GetProperty("ghost").GetProperty("classification").GetString()));
        Assert.Equal(["UnconfirmedSensorUnknown"], flagged.Flags());
        Assert.Equal([variant], (await factory.GhostReasonsAsync(id))!.Split(','));
    }

    [Fact]
    public async Task Release_RestartAcrossExpiry_ExactlyOnceWithin60s()
    {
        // US-011-AC8 / BT-21: stop 10:09:50, start 10:10:20 (settle 5 s) ⇒ no decision before listening ≥ settle, then
        // released exactly once ≤ 60 s after start; a third start changes nothing.
        var path = SpacePulseApiFactory.NewTempDatabasePath();
        var settings = new Dictionary<string, string?> { ["SpacePulse:Bookings:GhostSettleSeconds"] = "5" };
        try
        {
            string id;
            var clock1 = new TestClock(At(9, 0));
            using (var first = GhostKit.EvaluatorHost(clock1, settings: settings, databasePath: path, keepDatabase: true))
            {
                using var emma = await first.SignInAsync(SpacePulseApiFactory.Emma);
                id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
                await new DeviceFeed(first, clock1).SeriesAsync("orion", "vacant", At(9, 48), At(10, 9, 50), Every5s);
            }

            var clock2 = new TestClock(At(10, 10, 20));
            var events2 = new BookingChangeRecorder();
            string? evaluatedAt;
            using (var second = GhostKit.EvaluatorHost(clock2, events2, settings, path, keepDatabase: true))
            {
                using var emma = await second.SignInAsync(SpacePulseApiFactory.Emma);
                await GhostKit.LetEvaluatorTickAsync(2);
                Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status()); // listening 0 s < settle
                clock2.Set(At(10, 10, 24));
                await GhostKit.LetEvaluatorTickAsync(2);
                Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status()); // listening 4 s < settle

                clock2.Set(At(10, 10, 26));
                var released = await emma.WaitForBookingAsync(id, b => b.Status() != "Confirmed");

                Assert.Equal("AutoReleased", released.Status());
                var releasedAt = released.GetProperty("ghost").Time("evaluatedAtUtc");
                Assert.InRange(releasedAt - At(10, 10, 20), TimeSpan.Zero, TimeSpan.FromSeconds(60));
                evaluatedAt = released.GetProperty("ghost").GetProperty("evaluatedAtUtc").GetString();
                Assert.Equal([BookingChangeReason.AutoReleased], events2.ReasonsFor(id));
                Assert.Single(second.Logs.Entries, e => e.Contains($"Booking {id} room orion → AutoReleased", StringComparison.OrdinalIgnoreCase));
            }

            var clock3 = new TestClock(At(10, 11));
            var events3 = new BookingChangeRecorder();
            using var third = GhostKit.EvaluatorHost(clock3, events3, settings, path);
            using var emmaAgain = await third.SignInAsync(SpacePulseApiFactory.Emma);
            clock3.Set(At(10, 11, 10));
            await GhostKit.LetEvaluatorTickAsync(2);
            var final = await emmaAgain.GetBookingAsync(id);
            Assert.Equal(("AutoReleased", evaluatedAt), (final.Status(), final.GetProperty("ghost").GetProperty("evaluatedAtUtc").GetString()));
            Assert.Empty(events3.Events);
            Assert.DoesNotContain(third.Logs.Entries, e => e.Contains("→ AutoReleased", StringComparison.Ordinal));
        }
        finally
        {
            SpacePulseApiFactory.DeleteDatabase(path);
        }
    }

    [Fact]
    public async Task Release_QueuedOccupiedDeliveredAfterGrace_Unverified()
    {
        // BT-27 / SR-REL-01(g) / F-15: broker outage 10:09:45–10:10:21; the queued Occupied (deviceTime 10:09:55) is
        // delivered at 10:10:21 ⇒ LateOccupied ⇒ Unverified, not released, not checked in.
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var ingestion = factory.Services.GetRequiredService<IOccupancyIngestion>();
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 9, 45), Every5s);

        ingestion.ReportListening(null); // broker connection lost
        clock.Set(At(10, 10, 21));
        await GhostKit.LetEvaluatorTickAsync(2);
        Assert.Equal("Confirmed", (await emma.GetBookingAsync(id)).Status()); // not listening ⇒ no decision
        ingestion.ReportListening(clock.GetUtcNow()); // reconnected; persistent session delivers the queued message
        Assert.True((await feed.SendAsync("orion", "occupied", deviceTime: At(10, 9, 55))).Accepted);

        clock.Set(At(10, 10, 23));
        var flagged = await emma.WaitForBookingAsync(id, b => b.GetProperty("ghost").ValueKind != System.Text.Json.JsonValueKind.Null);

        Assert.Equal(("Confirmed", "Unverified"), (flagged.Status(), flagged.GetProperty("ghost").GetProperty("classification").GetString()));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, flagged.GetProperty("checkIn").ValueKind);
        Assert.Contains("LateOccupied", (await factory.GhostReasonsAsync(id))!.Split(','));
    }

    [Fact]
    public async Task Release_AdapterNotListening_NoDecision_until_reconnected_for_settle()
    {
        // BT-26 API part (ARCH-DEC-ITER02-21a): listening null ⇒ nothing; reconnect ⇒ decided only after settle (1 s here).
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = GhostKit.EvaluatorHost(clock, events);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var feed = new DeviceFeed(factory, clock);
        var ingestion = factory.Services.GetRequiredService<IOccupancyIngestion>();
        var id = (await emma.BookAsync("orion", At(10, 0), At(11, 0))).Id();
        await feed.SeriesAsync("orion", "vacant", At(9, 48), At(10, 10), Every5s);

        ingestion.ReportListening(null);
        clock.Set(At(10, 10, 5));
        await GhostKit.LetEvaluatorTickAsync(2);
        ingestion.ReportListening(clock.GetUtcNow());
        await GhostKit.LetEvaluatorTickAsync(2);
        var undecided = await emma.GetBookingAsync(id);
        Assert.Equal(("Confirmed", System.Text.Json.JsonValueKind.Null), (undecided.Status(), undecided.GetProperty("ghost").ValueKind));
        Assert.Equal([BookingChangeReason.Created], events.ReasonsFor(id));

        clock.Set(At(10, 10, 7));
        Assert.Equal("AutoReleased", (await emma.WaitForBookingAsync(id, b => b.Status() != "Confirmed")).Status());
    }

    [Fact]
    public async Task Release_ManualCheckInWithVacantSensor_NotReleased_and_manual_check_in_on_Unknown_room_sets_no_flag()
    {
        // SR-REL-03 (demo beat Vega), US-012-AC1 ("never auto-released") and US-012-AC4 (Unknown room, no flag).
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock);
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);
        var feed = new DeviceFeed(factory, clock);
        var vega = (await emma.BookAsync("vega", At(10, 0), At(11, 0))).Id();
        var orion = (await ben.BookAsync("orion", At(10, 0), At(11, 0))).Id(); // Orion has no data ⇒ Unknown

        await feed.SeriesAsync("vega", "vacant", At(9, 48), At(10, 10), Every5s, async t =>
        {
            if (t == At(9, 55))
            {
                clock.Set(t.AddSeconds(-1));
                using var response = await emma.CheckInAsync(vega);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
            else if (t == At(10, 5))
            {
                clock.Set(t.AddSeconds(-1));
                using var response = await ben.CheckInAsync(orion);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        });
        clock.Set(At(10, 10, 30));
        await GhostKit.LetEvaluatorTickAsync();

        foreach (var (client, id) in new[] { (emma, vega), (ben, orion) })
        {
            var booking = await client.GetBookingAsync(id);
            Assert.Equal(("CheckedIn", "Manual"), (booking.Status(), booking.GetProperty("checkIn").GetProperty("method").GetString()));
            Assert.Equal(System.Text.Json.JsonValueKind.Null, booking.GetProperty("ghost").ValueKind);
            Assert.Empty(booking.Flags());
        }
    }

    [Fact]
    public async Task CheckInVsRelease_AtGraceBoundary_5Rounds_ExactlyOneOutcome_NoServerErrors()
    {
        // BT-23: manual check-in at exactly grace expiry races the running evaluator (settle 0), 5 rounds (waiver W-ITER02-1).
        var users = Enumerable.Range(1, 4)
            .Select(i => new SpacePulseApiFactory.TestUser(
                string.Create(CultureInfo.InvariantCulture, $"race{i}@spacepulse.local"),
                string.Create(CultureInfo.InvariantCulture, $"Race {i}"),
                "Employee",
                string.Create(CultureInfo.InvariantCulture, $"Race-User-Pass-{i:00}!")))
            .ToArray();
        var clock = new TestClock(At(9, 0));
        var events = new BookingChangeRecorder();
        using var factory = new SpacePulseApiFactory
        {
            Time = clock,
            GhostEvaluator = true,
            ExtraUsers = users,
            Settings = new Dictionary<string, string?>
            {
                ["SpacePulse:Bookings:GhostSettleSeconds"] = "0",
                ["SpacePulse:Timers:StaleThresholdSeconds"] = "120",
            },
            ConfigureServices = events.Register,
        };
        var clients = new List<HttpClient>();
        foreach (var user in users)
        {
            clients.Add(await factory.SignInAsync(user));
        }

        var rooms = new[] { "cygnus", "lyra", "nova", "orion", "polaris", "vega" };
        var rounds = new List<(HttpClient Client, string Id, string Room, DateTimeOffset Grace)>();
        for (var i = 0; i < Rounds; i++)
        {
            var start = At(10, 0).AddMinutes(15 * i);
            var booking = await clients[i % 4].BookAsync(rooms[i % 6], start, start.AddMinutes(15));
            rounds.Add((clients[i % 4], booking.Id(), rooms[i % 6], booking.GetProperty("checkInWindow").Time("graceExpiresAtUtc")));
        }

        // Known-Vacant evidence for every window (every 100 s, stale 120 s), injected in global time order.
        var evidence = rounds
            .SelectMany(r => Enumerable.Range(0, 14).Select(k => (Time: r.Grace.AddMinutes(-20).AddSeconds(-100 + (100 * k)), r.Room)))
            .Where(e => e.Time <= rounds[^1].Grace)
            .Distinct()
            .OrderBy(e => e.Time)
            .ToList();
        var feed = new DeviceFeed(factory, clock);
        var next = 0;
        var outcomes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < rounds.Count; i++)
        {
            var (client, id, _, grace) = rounds[i];
            for (; next < evidence.Count && evidence[next].Time <= grace; next++)
            {
                Assert.True((await feed.SendAtAsync(evidence[next].Time, evidence[next].Room, "vacant")).Accepted);
            }

            clock.Set(grace);
            await Task.Delay((i * 277) % 1100, Ct); // spread the request over the evaluator's 1 s tick
            using var response = await client.CheckInAsync(id);
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, $"round {i}: {(int)response.StatusCode}");
            var decided = await client.WaitForBookingAsync(id, b => b.Status() != "Confirmed");
            var reasons = events.ReasonsFor(id);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Assert.Equal(("CheckedIn", "Manual"), (decided.Status(), decided.GetProperty("checkIn").GetProperty("method").GetString()));
                Assert.Equal(System.Text.Json.JsonValueKind.Null, decided.GetProperty("ghost").ValueKind);
                Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], reasons);
            }
            else
            {
                await response.AssertProblemAsync(HttpStatusCode.Conflict, "booking.invalid-state", "Booking was released");
                Assert.Equal("AutoReleased", decided.Status());
                Assert.Equal(System.Text.Json.JsonValueKind.Null, decided.GetProperty("checkIn").ValueKind);
                Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], reasons);
            }

            outcomes[decided.Status()] = outcomes.GetValueOrDefault(decided.Status()) + 1;
        }

        Assert.Equal(Rounds, outcomes.Values.Sum());
        TestContext.Current.TestOutputHelper?.WriteLine($"BT-23 outcomes: {string.Join(", ", outcomes.Select(o => $"{o.Key}={o.Value}"))}");
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Contains("failed", StringComparison.OrdinalIgnoreCase) && e.Contains("Ghost", StringComparison.Ordinal));
        foreach (var client in clients)
        {
            client.Dispose();
        }
    }

    [Fact]
    public async Task ReleaseFlow_LogsContainNoTitleOrNames()
    {
        // SR-REL-06 marker test across manual check-in, presence check-in, auto-release and Unverified (all levels).
        const string TitleMarker = "TITLE-MARKER-c41d";
        var clock = new TestClock(At(9, 0));
        using var factory = GhostKit.EvaluatorHost(clock, settings: new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Default"] = "Debug",
            ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Debug",
        });
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var ben = await factory.SignInAsync(SpacePulseApiFactory.Ben);
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);
        var feed = new DeviceFeed(factory, clock);
        var released = (await emma.BookAsync("orion", At(10, 0), At(11, 0), title: TitleMarker)).Id();
        var unverified = (await ben.BookAsync("lyra", At(10, 0), At(11, 0), title: TitleMarker)).Id();
        var manual = (await felix.BookAsync("nova", At(10, 0), At(11, 0), title: TitleMarker)).Id();
        var presence = (await emma.BookAsync("vega", At(12, 0), At(13, 0), title: TitleMarker)).Id();

        await feed.SeriesAsync("orion", "vacant", At(9, 49), At(10, 10), TimeSpan.FromSeconds(20), async t =>
        {
            if (t == At(9, 55, 40))
            {
                using var response = await felix.CheckInAsync(manual);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        });
        clock.Set(At(10, 10, 30));
        await emma.WaitForBookingAsync(released, b => b.Status() == "AutoReleased");
        await ben.WaitForBookingAsync(unverified, b => b.Flags().Count > 0);
        await feed.SendAtAsync(At(11, 55), "vega", "occupied");
        Assert.Equal("CheckedIn", (await emma.GetBookingAsync(presence)).Status());

        var logs = string.Join('\n', factory.Logs.Entries);
        foreach (var id in new[] { released, unverified, manual, presence })
        {
            Assert.Contains(id, logs, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(TitleMarker, logs, StringComparison.Ordinal);
        foreach (var user in new[] { SpacePulseApiFactory.Emma, SpacePulseApiFactory.Ben, SpacePulseApiFactory.Felix })
        {
            Assert.DoesNotContain(user.Email, logs, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(user.DisplayName, logs, StringComparison.Ordinal);
        }
    }

    private static void RemovePresenceHandler(IServiceCollection services)
    {
        var handler = services
            .Where(d => d.ServiceType == typeof(IIntegrationEventHandler<RoomOccupancyUpdated>) && d.ImplementationType?.Name == "PresenceCheckInHandler")
            .ToList();
        Assert.Single(handler);
        services.Remove(handler[0]);
    }
}
