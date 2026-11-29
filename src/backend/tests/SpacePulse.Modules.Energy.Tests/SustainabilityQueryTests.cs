using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Domain;
using Xunit;
using static SpacePulse.Modules.Energy.Tests.Vienna;

namespace SpacePulse.Modules.Energy.Tests;

/// <summary>ET-07 (feat-007-008 design §6, BR-026 v2): KPI computation of E1 — only confirmed Eco time counts, never rounded.</summary>
public sealed class SustainabilityQueryTests
{
    private const double Precision = 1e-9;
    private static readonly string[] SixRooms = ["cygnus", "lyra", "nova", "orion", "polaris", "vega"];
    private static readonly DateTimeOffset AsOf = Local(2026, 11, 28, 12);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task US_023_AC3_counting_rules_fixture_gives_2_5_h_1_25_kWh_0_25_kg()
    {
        await using var h = await EngineHarness.CreateAsync(null, SixRooms);
        await h.InsertAsync(
            // Orion: Eco confirmed 10:00:00 → Comfort decided 10:30:00 (0.50 h)
            Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            Row("orion", EnergyMode.Comfort, Local(2026, 11, 28, 10, 30), CommandState.Confirmed, Local(2026, 11, 28, 10, 30, 1), trigger: ModeTrigger.Occupied),
            // Vega: Eco Unconfirmed (no acknowledgement) 10:00–10:30 (0 h)
            Row("vega", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Unconfirmed, reason: UnconfirmedReason.NoAcknowledgement),
            Row("vega", EnergyMode.Comfort, Local(2026, 11, 28, 10, 30), CommandState.Confirmed, Local(2026, 11, 28, 10, 30, 1), trigger: ModeTrigger.Occupied),
            // Lyra: sent 10:00:00, confirmed 10:00:02 → Comfort decided 11:00:02 (1.00 h)
            Row("lyra", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10, 0, 2)),
            Row("lyra", EnergyMode.Comfort, Local(2026, 11, 28, 11, 0, 2), CommandState.Confirmed, Local(2026, 11, 28, 11, 0, 3), trigger: ModeTrigger.Occupied),
            // Nova: Eco confirmed 23:30 yesterday → Comfort decided 00:30 today (0.50 h, clipped at midnight)
            Row("nova", EnergyMode.Comfort, Local(2026, 11, 27, 8), CommandState.Confirmed, Local(2026, 11, 27, 8, 0, 1), trigger: ModeTrigger.Occupied),
            Row("nova", EnergyMode.Eco, Local(2026, 11, 27, 23, 29, 58), CommandState.Confirmed, Local(2026, 11, 27, 23, 30)),
            Row("nova", EnergyMode.Comfort, Local(2026, 11, 28, 0, 30), CommandState.Confirmed, Local(2026, 11, 28, 0, 30, 1), trigger: ModeTrigger.Booking),
            // Cygnus: Eco confirmed 10:00, became Unknown → Comfort decided 10:30 (0.50 h)
            Row("cygnus", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            Row("cygnus", EnergyMode.Comfort, Local(2026, 11, 28, 10, 30), CommandState.Unconfirmed, reason: UnconfirmedReason.DeviceOffline, trigger: ModeTrigger.Unknown),
            // Polaris: Eco pending then superseded (0 h)
            Row("polaris", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Superseded),
            Row("polaris", EnergyMode.Comfort, Local(2026, 11, 28, 10, 0, 5), CommandState.Pending, trigger: ModeTrigger.Occupied));

        var result = await h.CreateQuery().GetTodayAsync(AsOf, Ct);

        Assert.Equal(2.5, result.EcoHours, Precision);
        Assert.Equal(1.25, result.EstimatedKwh, Precision);
        Assert.Equal(0.25, result.EstimatedCo2eKg, Precision);
        Assert.Equal((0.5, 0.2), (result.PowerDeltaKw, result.EmissionFactorKgPerKwh));
        Assert.Equal(["Cygnus", "Lyra", "Nova", "Orion", "Polaris", "Vega"], result.Rooms.Select(r => r.Name).ToArray());
        Assert.Equal([0.5, 1.0, 0.5, 0.5, 0.0, 0.0], result.Rooms.Select(r => Math.Round(r.EcoHours, 9)).ToArray());
        Assert.Equal(result.EcoHours, result.Rooms.Sum(r => r.EcoHours), Precision);
        Assert.Equal(result.EstimatedKwh, result.Rooms.Sum(r => r.EstimatedKwh), Precision);
        Assert.Equal((AsOf, new DateTimeOffset(2026, 11, 27, 23, 0, 0, TimeSpan.Zero), "Europe/Vienna"), (result.AsOfUtc, result.PeriodStartUtc, result.TimeZone));
        Assert.Equal(["SIMULATED"], result.EvidenceClasses);
    }

    [Theory]
    [InlineData(0.5, 5.0)]
    [InlineData(1.0, 10.0)]
    public async Task US_023_AC2_ten_confirmed_Eco_hours_times_power_delta(double powerDelta, double expectedKwh)
    {
        await using var h = await EngineHarness.CreateAsync(null, SixRooms);
        await h.InsertAsync(
            Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            Row("vega", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            Row("lyra", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            Row("nova", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.ConfirmedLate, Local(2026, 11, 28, 10), UnconfirmedReason.NoAcknowledgement),
            Row("cygnus", EnergyMode.Eco, Local(2026, 11, 28, 11), CommandState.Confirmed, Local(2026, 11, 28, 11)),
            Row("polaris", EnergyMode.Eco, Local(2026, 11, 28, 10, 59, 58), CommandState.Confirmed, Local(2026, 11, 28, 11)));

        var result = await h.CreateQuery(new EnergyOptions { PowerDeltaKw = powerDelta }).GetTodayAsync(AsOf, Ct);

        Assert.Equal(10.0, result.EcoHours, Precision); // open intervals accrue to asOf
        Assert.Equal(expectedKwh, result.EstimatedKwh, Precision);
        Assert.Equal(expectedKwh * 0.2, result.EstimatedCo2eKg, Precision);
        Assert.All(result.Rooms, r => Assert.Equal(powerDelta, r.PowerDeltaKw));
    }

    [Fact]
    public async Task US_023_AC7_empty_state_is_all_zeros_with_all_device_fed_rooms_listed()
    {
        await using var h = await EngineHarness.CreateAsync(null, SixRooms);

        var result = await h.CreateQuery().GetTodayAsync(AsOf, Ct);

        Assert.Equal((0d, 0d, 0d), (result.EcoHours, result.EstimatedKwh, result.EstimatedCo2eKg));
        Assert.Equal(new RoomHoursRecoveredDtoView(0, 0, 0, 0), RoomHoursRecoveredDtoView.Of(result.RoomHoursRecovered));
        Assert.Equal(6, result.Rooms.Count);
        Assert.All(result.Rooms, r => Assert.Equal((0d, 0d), (r.EcoHours, r.EstimatedKwh)));
        Assert.DoesNotContain(result.Rooms, r => r.RoomId == "atlas");
        Assert.NotNull(result.EcoTimers);
    }

    [Theory]
    [InlineData(3, 29, 11.0)] // DST starts 02:00 → 03:00 (local day has 23 h)
    [InlineData(10, 25, 13.0)] // DST ends 03:00 → 02:00 (local day has 25 h)
    [InlineData(11, 28, 12.0)]
    public async Task Open_interval_from_yesterday_is_clipped_at_local_midnight_also_on_DST_days(int month, int day, double expectedHours)
    {
        await using var h = await EngineHarness.CreateAsync(null, "nova");
        var yesterday22 = Local(2026, month, day, 0).AddHours(-2); // 22:00 local the day before (no DST jump then)
        await h.InsertAsync(Row("nova", EnergyMode.Eco, yesterday22.AddSeconds(-2), CommandState.Confirmed, yesterday22));
        var asOf = Local(2026, month, day, 12);

        var result = await h.CreateQuery().GetTodayAsync(asOf, Ct);

        Assert.Equal(Local(2026, month, day, 0), result.PeriodStartUtc);
        Assert.Equal(expectedHours, result.EcoHours, Precision);
    }

    [Theory]
    [InlineData(false, 0.5)] // unconfirmed resync ends the interval; nothing counts afterwards
    [InlineData(true, 0.5 + 1.5 - (10d / 3600))] // confirmed resync counts again from its own confirmation
    public async Task Resync_row_ends_the_previous_interval(bool resyncConfirmed, double expectedHours)
    {
        await using var h = await EngineHarness.CreateAsync(null, "orion");
        await h.InsertAsync(
            Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 10), CommandState.Confirmed, Local(2026, 11, 28, 10)),
            resyncConfirmed
                ? Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 10, 30), CommandState.Confirmed, Local(2026, 11, 28, 10, 30, 10), trigger: ModeTrigger.Resync)
                : Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 10, 30), CommandState.Unconfirmed, reason: UnconfirmedReason.NoAcknowledgement, trigger: ModeTrigger.Resync));

        var result = await h.CreateQuery().GetTodayAsync(AsOf, Ct);

        Assert.Equal(expectedHours, result.EcoHours, Precision);
    }

    [Fact]
    public async Task Pending_Eco_counts_zero_until_confirmed()
    {
        await using var h = await EngineHarness.CreateAsync(null, "orion");
        await h.InsertAsync(Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 11), CommandState.Pending));

        Assert.Equal(0d, (await h.CreateQuery().GetTodayAsync(AsOf, Ct)).EcoHours);
    }

    [Fact]
    public async Task Per_room_power_override_and_totals_are_sums_of_unrounded_rows()
    {
        await using var h = await EngineHarness.CreateAsync(null, "orion", "vega");
        await h.InsertAsync(
            Row("orion", EnergyMode.Eco, Local(2026, 11, 28, 11, 0, 0), CommandState.Confirmed, Local(2026, 11, 28, 11, 0, 1)),
            Row("vega", EnergyMode.Eco, Local(2026, 11, 28, 11, 20), CommandState.Confirmed, Local(2026, 11, 28, 11, 20)));
        var options = new EnergyOptions { RoomPowerDeltaKw = new Dictionary<string, double>(StringComparer.Ordinal) { ["orion"] = 1.5 } };

        var result = await h.CreateQuery(options).GetTodayAsync(AsOf, Ct);

        var orion = result.Rooms.Single(r => r.RoomId == "orion");
        var vega = result.Rooms.Single(r => r.RoomId == "vega");
        Assert.Equal((1.5, 0.5), (orion.PowerDeltaKw, vega.PowerDeltaKw));
        Assert.Equal((3599d / 3600) * 1.5, orion.EstimatedKwh, Precision); // unrounded (0.99972… h)
        Assert.Equal(orion.EstimatedKwh + vega.EstimatedKwh, result.EstimatedKwh, Precision);
        Assert.Equal(orion.EcoHours + vega.EcoHours, result.EcoHours, Precision);
    }

    [Fact]
    public async Task US_023_AC4_room_hours_recovered_for_todays_releases()
    {
        await using var h = await EngineHarness.CreateAsync(null, SixRooms);
        var releases = new FakeReleases();
        releases.Released.AddRange(
        [
            new ReleasedBookingDto("orion", BookingStatus.AutoReleased, Local(2026, 11, 28, 11), Local(2026, 11, 28, 10, 15)),
            new ReleasedBookingDto("lyra", BookingStatus.AutoReleased, Local(2026, 11, 28, 14), Local(2026, 11, 28, 13, 15)),
            new ReleasedBookingDto("vega", BookingStatus.ReleasedEarly, Local(2026, 11, 28, 16), Local(2026, 11, 28, 15, 15)),
            new ReleasedBookingDto("nova", BookingStatus.AutoReleased, Local(2026, 11, 27, 11), Local(2026, 11, 27, 10, 15)),
        ]);
        var asOf = Local(2026, 11, 28, 18);

        var result = await h.CreateQuery(releases: releases).GetTodayAsync(asOf, Ct);

        Assert.Equal(new RoomHoursRecoveredDtoView(2.25, 3, 2, 1), RoomHoursRecoveredDtoView.Of(result.RoomHoursRecovered));
        Assert.Equal((Local(2026, 11, 28, 0), asOf), releases.LastWindow);
    }

    private static ModeCommand Row(
        string roomId,
        EnergyMode mode,
        DateTimeOffset decidedAt,
        CommandState state,
        DateTimeOffset? confirmedAt = null,
        UnconfirmedReason? reason = null,
        ModeTrigger trigger = ModeTrigger.Vacant)
    {
        var row = ModeCommand.Decide(Guid.NewGuid(), roomId, $"sim-{roomId}-01", mode, trigger, decidedAt);
        row.State = state;
        row.ConfirmedAtUtc = confirmedAt;
        row.UnconfirmedReason = reason;
        row.Attempts = 1;
        row.IssuedAtUtc = decidedAt;
        row.ExpiresAtUtc = decidedAt.AddSeconds(20);
        row.LastAttemptAtUtc = decidedAt;
        row.FinalizedAtUtc = state == CommandState.Pending ? null : confirmedAt ?? decidedAt.AddSeconds(15);
        return row;
    }

    private sealed record RoomHoursRecoveredDtoView(double Hours, int ReleasedBookings, int AutoReleased, int ReleasedEarly)
    {
        public static RoomHoursRecoveredDtoView Of(Contracts.RoomHoursRecoveredDto dto) => new(Math.Round(dto.Hours, 9), dto.ReleasedBookings, dto.AutoReleased, dto.ReleasedEarly);
    }
}
