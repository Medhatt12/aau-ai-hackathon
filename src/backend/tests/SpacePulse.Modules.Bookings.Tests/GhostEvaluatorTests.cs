using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.EvaluatorHarness;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>
/// <c>GhostBookingEvaluator</c> (design §4.3, ADR-0010) with fake Occupancy contracts: exactly-once transitions, claim release,
/// listening guard (BT-26), settle, catch-up, SR-REL-01/02/03. Booking: Orion 10:00–11:00 on D, window 09:50–10:10.
/// </summary>
public sealed class GhostEvaluatorTests
{
    private static readonly Guid Emma = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Release_VerifiedGhost_AutoReleasesOnce_FreesAllClaims_PublishesOneEvent()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.Database.Time.SetUtcNow(D(10, 10, 5));

        var first = await harness.NewEvaluator().RunOnceAsync(Ct);
        var second = await harness.NewEvaluator().RunOnceAsync(Ct);

        Assert.Equal((1, 0), (first, second));
        Assert.Equal(("orion", D(9, 50), D(10, 10)), Assert.Single(harness.History.Calls));
        var released = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal(BookingStatus.AutoReleased, released.Status);
        Assert.Equal(new GhostDto(GhostClassification.Verified, D(10, 10, 5)), released.Ghost);
        Assert.Equal(D(10, 10, 5), released.EffectiveEndUtc);
        Assert.Null(released.CheckIn);
        Assert.Empty(released.Flags);
        await using var db = harness.Database.NewContext();
        Assert.Equal(0, await db.RoomClaims.CountAsync(Ct));
        Assert.Equal(0, await db.UserClaims.CountAsync(Ct));
        var row = await db.Bookings.AsNoTracking().SingleAsync(Ct);
        Assert.Equal(1.0, row.GhostCoverage);
        Assert.Null(row.GhostReasons);
        Assert.Equal(D(10, 10, 5), row.ReleasedAtUtc);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], harness.ReasonsFor(booking.BookingId));
        var changed = harness.Events.BookingChanges[^1];
        Assert.Equal((Emma, "orion", BookingStatus.AutoReleased), (changed.UserId, changed.RoomId, changed.Booking.Status));
    }

    [Fact]
    public async Task Release_TwoJobLoopsConcurrent_ExactlyOnce()
    {
        // SR-REL-02: two concurrent loops over the same candidates ⇒ one transition and one event per booking.
        await using var harness = await CreateAsync();
        var ids = new List<Guid>();
        for (var hour = 8; hour < 18; hour++)
        {
            ids.Add((await harness.BookAsync(Guid.NewGuid(), "orion", D(hour), D(hour + 1))).BookingId);
        }

        harness.Database.Time.SetUtcNow(D(19));

        var results = await Task.WhenAll(harness.NewEvaluator().RunOnceAsync(Ct), harness.NewEvaluator().RunOnceAsync(Ct));

        Assert.Equal(10, results.Sum());
        Assert.All(ids, id => Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], harness.ReasonsFor(id)));
        await using var db = harness.Database.NewContext();
        Assert.Equal(10, await db.Bookings.CountAsync(b => b.Status == BookingStatus.AutoReleased && b.GhostEvaluatedAtUtc != null, Ct));
    }

    [Fact]
    public async Task Release_AdapterNotListening_NoDecision()
    {
        // BT-26 / SR-REL-01(g) / ARCH-DEC-ITER02-21a
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var evaluator = harness.NewEvaluator(settleSeconds: 5);
        harness.Database.Time.SetUtcNow(D(10, 12));

        harness.Ingestion.ListeningSinceUtc = null; // disconnected
        Assert.Equal(0, await evaluator.RunOnceAsync(Ct));
        harness.Ingestion.ListeningSinceUtc = D(10, 11, 56); // reconnected 4 s ago < settle
        Assert.Equal(0, await evaluator.RunOnceAsync(Ct));

        var undecided = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.Confirmed, (GhostDto?)null), (undecided.Status, undecided.Ghost));
        Assert.Empty(harness.History.Calls);
        Assert.Equal([BookingChangeReason.Created], harness.ReasonsFor(booking.BookingId));

        harness.Ingestion.ListeningSinceUtc = D(10, 11, 55); // exactly settle ⇒ listening long enough
        Assert.Equal(1, await evaluator.RunOnceAsync(Ct));
        Assert.Equal(BookingStatus.AutoReleased, (await harness.GetAsync(Emma, booking.BookingId)).Status);
    }

    [Fact]
    public async Task Release_listening_stops_between_evidence_read_and_transaction_no_decision()
    {
        // Guard is checked again immediately before each candidate's transaction.
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.Database.Time.SetUtcNow(D(10, 12));
        harness.History.Summary = (room, from, to) =>
        {
            harness.Ingestion.ListeningSinceUtc = null; // broker drops while the evidence is read
            return FakeHistory.Vacant(room, from, to);
        };

        Assert.Equal(0, await harness.NewEvaluator().RunOnceAsync(Ct));

        Assert.Equal(BookingStatus.Confirmed, (await harness.GetAsync(Emma, booking.BookingId)).Status);
        Assert.Equal([BookingChangeReason.Created], harness.ReasonsFor(booking.BookingId));
    }

    [Fact]
    public async Task Candidates_wait_for_grace_expiry_plus_settle()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var evaluator = harness.NewEvaluator(settleSeconds: 5);

        harness.Database.Time.SetUtcNow(D(10, 10, 4).AddMilliseconds(999));
        Assert.Equal(0, await evaluator.RunOnceAsync(Ct));
        harness.Database.Time.SetUtcNow(D(10, 10, 5));
        Assert.Equal(1, await evaluator.RunOnceAsync(Ct));

        Assert.Single(harness.History.Calls);
        Assert.Equal(BookingStatus.AutoReleased, (await harness.GetAsync(Emma, booking.BookingId)).Status);
    }

    [Fact]
    public async Task US011_AC6_booking_created_after_its_start_is_evaluated_on_the_window_from_creation()
    {
        await using var harness = await CreateAsync();
        harness.Database.Time.SetUtcNow(D(10, 5));
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var evaluator = harness.NewEvaluator(settleSeconds: 0);

        Assert.Equal(new CheckInWindowDto(D(10, 5), D(10, 15)), booking.CheckInWindow);
        harness.Database.Time.SetUtcNow(D(10, 14, 59));
        Assert.Equal(0, await evaluator.RunOnceAsync(Ct));
        Assert.Equal(BookingStatus.Confirmed, (await harness.GetAsync(Emma, booking.BookingId)).Status);

        harness.Database.Time.SetUtcNow(D(10, 15));
        Assert.Equal(1, await evaluator.RunOnceAsync(Ct));
        Assert.Equal(("orion", D(10, 5), D(10, 15)), Assert.Single(harness.History.Calls));
    }

    [Fact]
    public async Task US011_AC3_unverified_sets_the_flag_once_keeps_status_and_claims()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.History.Summary = (room, from, to) =>
            new OccupancyWindowSummary(room, from, to, true, 0.5, false, null, OccupancyState.Unknown, []);
        harness.Database.Time.SetUtcNow(D(10, 10, 5));

        Assert.Equal(1, await harness.NewEvaluator().RunOnceAsync(Ct));
        harness.Database.Time.SetUtcNow(D(10, 30));
        harness.History.Summary = FakeHistory.Vacant; // no re-evaluation, even if later evidence looks clean (V-16)
        Assert.Equal(0, await harness.NewEvaluator().RunOnceAsync(Ct));

        var flagged = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal(BookingStatus.Confirmed, flagged.Status);
        Assert.Equal(["UnconfirmedSensorUnknown"], flagged.Flags);
        Assert.Equal(new GhostDto(GhostClassification.Unverified, D(10, 10, 5)), flagged.Ghost);
        Assert.Equal(D(11), flagged.EffectiveEndUtc);
        await using var db = harness.Database.NewContext();
        Assert.Equal(4, await db.RoomClaims.CountAsync(Ct));
        Assert.Equal("UnknownAtGraceExpiry,LowCoverage", (await db.Bookings.AsNoTracking().SingleAsync(Ct)).GhostReasons);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.Unconfirmed], harness.ReasonsFor(booking.BookingId));

        // The flag stays after the end (derived Completed).
        harness.Database.Time.SetUtcNow(D(11, 30));
        var completed = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.Completed, "UnconfirmedSensorUnknown"), (completed.Status, Assert.Single(completed.Flags)));
    }

    [Fact]
    public async Task US011_AC2_catch_up_presence_check_in_from_the_persisted_log()
    {
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.History.Summary = (room, from, to) =>
            new OccupancyWindowSummary(room, from, to, true, 1.0, true, D(10, 4), OccupancyState.Vacant, []);
        harness.Database.Time.SetUtcNow(D(10, 10, 5));

        Assert.Equal(1, await harness.NewEvaluator().RunOnceAsync(Ct));

        var checkedIn = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal(BookingStatus.CheckedIn, checkedIn.Status);
        Assert.Equal(new CheckInDto(D(10, 4), CheckInMethod.Presence), checkedIn.CheckIn);
        Assert.Null(checkedIn.Ghost);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], harness.ReasonsFor(booking.BookingId));
    }

    [Fact]
    public async Task Release_CheckedInBooking_NeverSelected()
    {
        // SR-REL-03 / US-012-AC1/AC4
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.Database.Time.SetUtcNow(D(9, 55));
        var (commands, _, db) = harness.Database.UseCases();
        await using (db)
        {
            Assert.True((await commands.CheckInAsync(new BookingCaller(Emma, "Employee"), booking.BookingId.ToString(), Ct)).IsSuccess);
        }

        harness.Database.Time.SetUtcNow(D(10, 30));
        Assert.Equal(0, await harness.NewEvaluator().RunOnceAsync(Ct));

        Assert.Empty(harness.History.Calls);
        var current = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.CheckedIn, (GhostDto?)null), (current.Status, current.Ghost));
        Assert.Empty(current.Flags);
    }

    [Fact]
    public async Task Evaluation_exception_means_no_release_and_the_booking_stays_a_candidate()
    {
        // SR-REL-01: an exception during evaluation ⇒ no release; next tick decides from persisted state.
        await using var harness = await CreateAsync();
        var failing = await harness.BookAsync(Emma, "orion", D(10), D(11));
        var other = await harness.BookAsync(Guid.NewGuid(), "vega", D(10), D(11));
        harness.History.Summary = (room, from, to) => room == "orion" ? throw new InvalidOperationException("db gone") : FakeHistory.Vacant(room, from, to);
        harness.Database.Time.SetUtcNow(D(10, 10, 5));

        Assert.Equal(1, await harness.NewEvaluator().RunOnceAsync(Ct)); // the failure does not stop the other candidate

        Assert.Equal(BookingStatus.Confirmed, (await harness.GetAsync(Emma, failing.BookingId)).Status);
        Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], harness.ReasonsFor(other.BookingId));
        harness.History.Summary = FakeHistory.Vacant;
        Assert.Equal(1, await harness.NewEvaluator().RunOnceAsync(Ct));
        Assert.Equal(BookingStatus.AutoReleased, (await harness.GetAsync(Emma, failing.BookingId)).Status);
    }

    [Fact]
    public async Task Late_evaluation_after_the_end_still_releases_with_effective_end_at_the_booking_end()
    {
        // Design §4.3 "late evaluation" (backend down past the booking end) — catch-up at startup (US-011-AC8).
        await using var harness = await CreateAsync();
        var booking = await harness.BookAsync(Emma, "orion", D(10), D(11));
        harness.Database.Time.SetUtcNow(D(11, 30));

        Assert.Equal(1, await harness.NewEvaluator().RunOnceAsync(Ct));

        var released = await harness.GetAsync(Emma, booking.BookingId);
        Assert.Equal((BookingStatus.AutoReleased, D(11)), (released.Status, released.EffectiveEndUtc));
    }

    [Fact]
    public async Task At_most_one_batch_per_tick_rest_on_the_next_tick_in_grace_order()
    {
        await using var harness = await CreateAsync();
        var users = Enumerable.Range(0, 55).Select(_ => Guid.NewGuid()).ToList();
        var rooms = new[] { "orion", "vega", "lyra" };
        for (var i = 0; i < users.Count; i++)
        {
            var start = D(7).AddMinutes(15 * (i / 3));
            await harness.BookAsync(users[i], rooms[i % 3], start, start.AddMinutes(15));
        }

        harness.Database.Time.SetUtcNow(D(21));
        var evaluator = harness.NewEvaluator();

        Assert.Equal(50, await evaluator.RunOnceAsync(Ct));
        Assert.Equal(5, await evaluator.RunOnceAsync(Ct));
        var order = harness.History.Calls.Select(c => c.To).ToList();
        Assert.Equal(order.Order(), order);
    }

    [Fact]
    public async Task CheckInVsRelease_AtGraceBoundary_Concurrent10x_CheckInWinsOrReleaseWithoutCheckIn_NeverBoth()
    {
        // SR-REL-02 / BT-23 (module level): B5 at exactly grace expiry vs the evaluator (settle 0), 10 rounds (waiver W-ITER02-1).
        await using var harness = await CreateAsync();
        var rooms = new[] { "orion", "vega", "lyra" };
        var bookings = new List<(Guid User, BookingDto Booking)>();
        for (var i = 0; i < 10; i++)
        {
            var user = Guid.NewGuid();
            var start = D(7).AddMinutes(15 * i);
            bookings.Add((user, await harness.BookAsync(user, rooms[i % 3], start, start.AddMinutes(15))));
        }

        var outcomes = new Dictionary<BookingStatus, int>();
        for (var round = 0; round < bookings.Count; round++)
        {
            var (user, booking) = bookings[round];
            harness.Database.Time.SetUtcNow(booking.CheckInWindow.GraceExpiresAtUtc);
            var (commands, _, db) = harness.Database.UseCases();
            await using (db)
            {
                // Alternate who starts first and stagger by a few ms so both interleavings occur.
                var evaluator = harness.NewEvaluator(settleSeconds: 0);
                Task<int> evaluate;
                Task<Outcome<BookingDto>> checkIn;
                if (round % 2 == 0)
                {
                    checkIn = Task.Run(() => commands.CheckInAsync(new BookingCaller(user, "Employee"), booking.BookingId.ToString(), Ct), Ct);
                    evaluate = Task.Run(() => evaluator.RunOnceAsync(Ct), Ct);
                }
                else
                {
                    evaluate = Task.Run(() => evaluator.RunOnceAsync(Ct), Ct);
                    checkIn = Task.Run(
                        async () =>
                        {
                            await Task.Delay(round % 7, Ct);
                            return await commands.CheckInAsync(new BookingCaller(user, "Employee"), booking.BookingId.ToString(), Ct);
                        },
                        Ct);
                }

                await Task.WhenAll(checkIn, evaluate);
                var checkInResult = await checkIn;

                var current = await harness.GetAsync(user, booking.BookingId);
                var reasons = harness.ReasonsFor(booking.BookingId);
                if (checkInResult.IsSuccess)
                {
                    Assert.Equal(BookingStatus.CheckedIn, current.Status);
                    Assert.Equal((CheckInMethod.Manual, (GhostDto?)null), (current.CheckIn!.Method, current.Ghost));
                    Assert.Equal([BookingChangeReason.Created, BookingChangeReason.CheckedIn], reasons);
                }
                else
                {
                    Assert.Equal("Booking was released", checkInResult.Error!.Detail);
                    Assert.Equal((BookingStatus.AutoReleased, (CheckInDto?)null), (current.Status, current.CheckIn));
                    Assert.Equal([BookingChangeReason.Created, BookingChangeReason.AutoReleased], reasons);
                }

                outcomes[current.Status] = outcomes.GetValueOrDefault(current.Status) + 1;
            }
        }

        Assert.Equal(10, outcomes.Values.Sum());
        TestContext.Current.TestOutputHelper?.WriteLine($"SR-REL-02 10x outcomes: {string.Join(", ", outcomes.Select(o => $"{o.Key}={o.Value}"))}");
    }
}
