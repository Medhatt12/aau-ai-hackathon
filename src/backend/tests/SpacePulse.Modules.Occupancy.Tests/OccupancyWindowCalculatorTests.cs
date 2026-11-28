using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary>
/// OT-09: <see cref="OccupancyWindowCalculator"/> table tests (design §3.4) — coverage with gaps/offline/unknown rows, the
/// 80 % boundary, StateAtEnd stale at <c>to</c>, each quality flag, reboot vs the row before the window, presence 09:48
/// excluded / 10:04 included, LateOccupied (ARCH-DEC-ITER02-21b). Window 09:50–10:10 (20 min), stale threshold 30 s.
/// </summary>
public sealed class OccupancyWindowCalculatorTests
{
    private static readonly DateTimeOffset From = At(9, 50);
    private static readonly DateTimeOffset To = At(10, 10);
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(30);
    private static readonly Guid BootA = Guid.Parse("aaaaaaaa-0000-4000-8000-000000000001");
    private static readonly Guid BootB = Guid.Parse("bbbbbbbb-0000-4000-8000-000000000002");

    [Fact]
    public void Vacant_every_5s_covers_the_whole_window_with_no_flags()
    {
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), To).Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(1.0, result.KnownCoverage, 9);
        Assert.False(result.EverOccupied);
        Assert.Null(result.FirstOccupiedReceivedAtUtc);
        Assert.Equal(OccupancyState.Vacant, result.StateAtEnd);
        Assert.Empty(result.QualityFlags);
    }

    [Fact]
    public void Coverage_GapCountsAsUnknown()
    {
        // last row 09:59:55 covers until 10:00:25; next row 10:04:00 ⇒ 215 s unknown of 1200 s
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), At(9, 59, 55)).VacantEvery5s(At(10, 4), To).Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(1 - (215.0 / 1200), result.KnownCoverage, 9);
        Assert.Equal(OccupancyState.Vacant, result.StateAtEnd);
    }

    [Theory]
    [InlineData(240, 0.80)] // exactly 20 % unknown ⇒ 0.80 (still verified by the classifier)
    [InlineData(252, 0.79)] // 21 % unknown
    public void Coverage_boundary_around_80_percent(int unknownSeconds, double expected)
    {
        var lastBeforeGap = At(9, 59, 55);
        var resume = lastBeforeGap + Stale + TimeSpan.FromSeconds(unknownSeconds);
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), lastBeforeGap).VacantEvery5s(resume, To).Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(expected, result.KnownCoverage, 9);
    }

    [Fact]
    public void Offline_row_ends_coverage_of_the_previous_observation()
    {
        var rows = new RowBuilder()
            .Observation(At(10, 0), OccupancyState.Vacant)
            .Offline(At(10, 0, 10))
            .Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(10.0 / 1200, result.KnownCoverage, 9);
        Assert.Equal(OccupancyState.Unknown, result.StateAtEnd);
        Assert.Empty(result.QualityFlags); // offline alone is not a quality flag
    }

    [Fact]
    public void Unknown_observation_covers_nothing_and_terminates_the_previous_one()
    {
        var rows = new RowBuilder()
            .Observation(At(10, 0), OccupancyState.Vacant)
            .Observation(At(10, 0, 5), OccupancyState.Unknown)
            .Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(5.0 / 1200, result.KnownCoverage, 9);
    }

    [Fact]
    public void Late_not_applied_and_rejected_rows_never_cover()
    {
        var rows = new RowBuilder()
            .Observation(At(10, 0), OccupancyState.Vacant, applied: false, late: true)
            .Observation(At(10, 1), OccupancyState.Vacant, applied: false, outOfOrder: true)
            .Rejected(At(10, 2))
            .Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(0, result.KnownCoverage);
        Assert.Equal(OccupancyState.Unknown, result.StateAtEnd);
    }

    [Fact]
    public void Coverage_from_a_row_before_the_window_counts_only_inside_it()
    {
        var rows = new RowBuilder().Observation(At(9, 49, 45), OccupancyState.Vacant).Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal(15.0 / 1200, result.KnownCoverage, 9);
    }

    [Theory]
    [InlineData(30, OccupancyState.Vacant)]
    [InlineData(31, OccupancyState.Unknown)]
    public void StateAtEnd_is_Unknown_when_the_last_row_is_stale_at_to(int secondsBeforeTo, OccupancyState expected)
    {
        var rows = new RowBuilder().Observation(To.AddSeconds(-secondsBeforeTo), OccupancyState.Vacant).Rows;

        Assert.Equal(expected, OccupancyWindowCalculator.Calculate(rows, From, To, Stale).StateAtEnd);
    }

    [Fact]
    public void StateAtEnd_ignores_rows_received_after_to()
    {
        var rows = new RowBuilder()
            .Observation(At(10, 9, 50), OccupancyState.Vacant)
            .Observation(At(10, 10, 5), OccupancyState.Occupied)
            .Rows;

        Assert.Equal(OccupancyState.Vacant, OccupancyWindowCalculator.Calculate(rows, From, To, Stale).StateAtEnd);
    }

    [Fact]
    public void Presence_at_0948_is_excluded_and_at_1004_included()
    {
        // US-011-AC5 / AC2 (backend receive time, BR-011)
        var before = new RowBuilder().Observation(At(9, 48), OccupancyState.Occupied).VacantEvery5s(At(9, 48, 5), To).Rows;
        var inside = new RowBuilder().VacantEvery5s(At(9, 49, 40), At(10, 3, 55)).Observation(At(10, 4), OccupancyState.Occupied).Observation(At(10, 4, 30), OccupancyState.Occupied).Rows;

        var excluded = OccupancyWindowCalculator.Calculate(before, From, To, Stale);
        var included = OccupancyWindowCalculator.Calculate(inside, From, To, Stale);

        Assert.False(excluded.EverOccupied);
        Assert.True(included.EverOccupied);
        Assert.Equal(At(10, 4), included.FirstOccupiedReceivedAtUtc);
    }

    [Fact]
    public void Not_applied_occupied_is_no_presence()
    {
        var rows = new RowBuilder().Observation(At(10, 4), OccupancyState.Occupied, applied: false, outOfOrder: true).Rows;

        Assert.False(OccupancyWindowCalculator.Calculate(rows, From, To, Stale).EverOccupied);
    }

    [Theory]
    [InlineData("ClockSkew")]
    [InlineData("Late")]
    [InlineData("OutOfOrder")]
    public void Row_flags_inside_the_window_become_quality_flags(string flag)
    {
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), To)
            .Observation(At(10, 3), OccupancyState.Vacant, clockSkew: flag == "ClockSkew", late: flag == "Late", outOfOrder: flag == "OutOfOrder", applied: flag == "ClockSkew")
            .Rows;

        Assert.Equal([flag], OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Rejected_row_inside_the_window_is_OutOfOrder()
    {
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), To).Rejected(At(10, 5)).Rows;

        Assert.Equal([OccupancyQualityFlags.OutOfOrder], OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Flags_outside_the_window_are_ignored()
    {
        var rows = new RowBuilder()
            .Observation(At(9, 49, 40), OccupancyState.Vacant, clockSkew: true)
            .Rejected(At(9, 49, 41))
            .VacantEvery5s(At(9, 49, 45), To)
            .Observation(At(10, 10, 10), OccupancyState.Vacant, clockSkew: true, late: true)
            .Rows;

        Assert.Empty(OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Reboot_inside_the_window_is_flagged()
    {
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), At(10, 1, 55)).WithBoot(BootB).VacantEvery5s(At(10, 2), To).Rows;

        Assert.Equal([OccupancyQualityFlags.Reboot], OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Reboot_against_the_row_before_the_window_is_flagged_same_boot_is_not()
    {
        var rebooted = new RowBuilder().Observation(At(8, 0), OccupancyState.Vacant).WithBoot(BootB).VacantEvery5s(At(9, 50), To).Rows;
        var sameBoot = new RowBuilder().Observation(At(8, 0), OccupancyState.Vacant).VacantEvery5s(At(9, 50), To).Rows;

        Assert.Equal([OccupancyQualityFlags.Reboot], OccupancyWindowCalculator.Calculate(rebooted, From, To, Stale).QualityFlags);
        Assert.Empty(OccupancyWindowCalculator.Calculate(sameBoot, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Reboot_before_the_window_is_not_flagged()
    {
        var rows = new RowBuilder().Observation(At(9, 0), OccupancyState.Vacant).WithBoot(BootB).VacantEvery5s(At(9, 49, 40), To).Rows;

        Assert.Empty(OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Release_QueuedOccupiedDeliveredAfterGrace_LateOccupied()
    {
        // BT-27 (Occupancy part): Vacant until 10:09:45, gap, Occupied deviceTime 10:09:55 received 10:10:21.
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), At(10, 9, 45))
            .Observation(At(10, 10, 21), OccupancyState.Occupied, deviceTime: At(10, 9, 55), clockSkew: true)
            .Rows;

        var result = OccupancyWindowCalculator.Calculate(rows, From, To, Stale);

        Assert.Equal([OccupancyQualityFlags.LateOccupied], result.QualityFlags);
        Assert.False(result.EverOccupied); // not a presence check-in (BR-011 receive time)
        Assert.Equal(OccupancyState.Vacant, result.StateAtEnd);
        Assert.Equal(1.0, result.KnownCoverage, 9);
    }

    [Fact]
    public void LateOccupied_ignores_timeSynced_unsynced_queued_Occupied_is_still_flagged()
    {
        // ARCH-DEC-ITER02-30: LateOccupied uses the raw deviceTime regardless of timeSynced (fail-safe direction only).
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), At(10, 9, 45))
            .Observation(At(10, 10, 40), OccupancyState.Occupied, clockSkew: true, deviceTime: At(10, 5))
            .Rows;

        Assert.Contains(OccupancyQualityFlags.LateOccupied, OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Theory]
    [InlineData(10, 10, 1)] // deviceTime after `to`
    [InlineData(9, 49, 59)] // deviceTime before `from`
    public void Occupied_received_after_to_with_device_time_outside_the_window_is_not_LateOccupied(int hour, int minute, int second)
    {
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), To)
            .Observation(At(10, 10, 21), OccupancyState.Occupied, deviceTime: At(hour, minute, second))
            .Rows;

        Assert.Empty(OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Vacant_received_after_to_with_device_time_inside_is_not_LateOccupied()
    {
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), To)
            .Observation(At(10, 10, 21), OccupancyState.Vacant, deviceTime: At(10, 9, 55))
            .Rows;

        Assert.Empty(OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Flags_are_reported_in_a_fixed_order()
    {
        var rows = new RowBuilder()
            .VacantEvery5s(At(9, 49, 40), At(10, 0))
            .Observation(At(10, 1), OccupancyState.Vacant, clockSkew: true)
            .Observation(At(10, 2), OccupancyState.Vacant, late: true, applied: false)
            .Rejected(At(10, 3))
            .WithBoot(BootB)
            .VacantEvery5s(At(10, 4), To)
            .Observation(At(10, 10, 21), OccupancyState.Occupied, deviceTime: At(10, 9, 55))
            .Rows;

        Assert.Equal(
            [OccupancyQualityFlags.ClockSkew, OccupancyQualityFlags.Late, OccupancyQualityFlags.OutOfOrder, OccupancyQualityFlags.Reboot, OccupancyQualityFlags.LateOccupied],
            OccupancyWindowCalculator.Calculate(rows, From, To, Stale).QualityFlags);
    }

    [Fact]
    public void Degenerate_window_has_no_coverage()
    {
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), To).Rows;

        Assert.Equal(0, OccupancyWindowCalculator.Calculate(rows, To, To, Stale).KnownCoverage);
    }

    [Fact]
    public void Row_order_of_the_input_does_not_matter()
    {
        var rows = new RowBuilder().VacantEvery5s(At(9, 49, 40), At(9, 59, 55)).VacantEvery5s(At(10, 4), To).Rows;
        var shuffled = rows.OrderBy(r => r.Id % 7).ThenByDescending(r => r.Id).ToList();

        Assert.Equal(
            OccupancyWindowCalculator.Calculate(rows, From, To, Stale).KnownCoverage,
            OccupancyWindowCalculator.Calculate(shuffled, From, To, Stale).KnownCoverage);
    }

    private static DateTimeOffset At(int hour, int minute, int second = 0) => new(2026, 12, 1, hour, minute, second, TimeSpan.Zero);

    private sealed class RowBuilder
    {
        private long nextId = 1;
        private Guid boot = BootA;

        public List<OccupancyEvent> Rows { get; } = [];

        public RowBuilder WithBoot(Guid bootId)
        {
            boot = bootId;
            return this;
        }

        public RowBuilder VacantEvery5s(DateTimeOffset first, DateTimeOffset last)
        {
            for (var t = first; t <= last; t = t.AddSeconds(5))
            {
                Observation(t, OccupancyState.Vacant);
            }

            return this;
        }

        public RowBuilder Observation(DateTimeOffset receivedAt, OccupancyState state, bool applied = true, bool clockSkew = false, bool late = false, bool outOfOrder = false, DateTimeOffset? deviceTime = null)
        {
            Rows.Add(new OccupancyEvent
            {
                Id = nextId++,
                RoomId = "orion",
                DeviceId = "sim-orion-01",
                BootId = boot,
                Kind = OccupancyEventKind.Observation,
                State = state,
                EvidenceClass = "SIMULATED",
                EventAtUtc = receivedAt,
                DeviceTimeUtc = deviceTime ?? receivedAt,
                ReceivedAtUtc = receivedAt,
                Applied = applied && !late,
                ClockSkew = clockSkew,
                Late = late,
                OutOfOrder = outOfOrder,
            });
            return this;
        }

        public RowBuilder Offline(DateTimeOffset receivedAt)
        {
            Rows.Add(new OccupancyEvent { Id = nextId++, RoomId = "orion", DeviceId = "sim-orion-01", BootId = boot, Kind = OccupancyEventKind.Offline, EvidenceClass = "SIMULATED", ReceivedAtUtc = receivedAt, Applied = true });
            return this;
        }

        public RowBuilder Rejected(DateTimeOffset receivedAt)
        {
            Rows.Add(new OccupancyEvent { Id = nextId++, RoomId = "orion", DeviceId = "sim-orion-01", BootId = boot, Kind = OccupancyEventKind.Rejected, EvidenceClass = "SIMULATED", ReceivedAtUtc = receivedAt, OutOfOrder = true, RejectReason = "out_of_order" });
            return this;
        }
    }
}
