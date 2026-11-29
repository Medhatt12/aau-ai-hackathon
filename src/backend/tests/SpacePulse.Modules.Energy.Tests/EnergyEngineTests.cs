using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Domain;
using SpacePulse.Modules.Energy.Jobs;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;

namespace SpacePulse.Modules.Energy.Tests;

/// <summary>
/// ET-02…ET-06 (feat-007-008 design §10): the single-writer engine driven wake-up by wake-up with a fake clock —
/// rule application, command lifecycle (retries, offline, acks, supersede, late ack), resync and restart.
/// Demo timers: D = 60 s, M = 60 s (unless stated), L = 900 s.
/// </summary>
public sealed class EnergyEngineTests
{
    private const string Orion = "orion";

    // ---------- ET-02: rule application (US-020-AC1…AC5) ----------

    [Fact]
    public async Task AC1_Eco_is_decided_on_the_first_tick_after_D_and_published_once_to_the_rooms_device()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();
        Assert.Empty(h.Publisher.Commands);
        Assert.Null(h.Energy(Orion)); // no decision yet ⇒ energy null (device boots in comfort)

        await h.AdvanceAndRunAsync(59);
        Assert.Empty(h.Publisher.Commands);

        await h.AdvanceAndRunAsync(1);
        var command = Assert.Single(h.Publisher.Commands);
        Assert.Equal((IndicatorMode.Eco, "sim-orion-01", 1, IndicatorCommandTrigger.Rule), (command.Mode, command.DeviceId, command.Attempt, command.Trigger));
        Assert.Equal((h.Time.GetUtcNow(), h.Time.GetUtcNow().AddSeconds(20)), (command.IssuedAtUtc, command.ExpiresAtUtc));

        var row = Assert.Single(await h.RowsAsync(Orion));
        Assert.Equal((command.CommandId, EnergyMode.Eco, ModeTrigger.Vacant, CommandState.Pending, 1), (row.CommandId, row.Mode, row.Trigger, row.State, row.Attempts));
        var energy = h.Energy(Orion)!;
        Assert.Equal(("Eco", "Pending", "VacantNoBookingSoon", "SIMULATED"), (energy.Mode, energy.State, energy.Reason, energy.EvidenceClass));
        Assert.Contains(Orion, h.Events.ModeChanges);
    }

    [Fact]
    public async Task AC2_Occupied_event_switches_to_Comfort_in_the_same_wake_up_regardless_of_M()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);

        h.SetOccupancy(Orion, OccupancyState.Occupied);
        await h.RunAsync(); // no clock advance: event-driven

        var comfort = h.Publisher.Last(Orion);
        Assert.Equal(IndicatorMode.Comfort, comfort.Mode);
        Assert.Equal(ModeTrigger.Occupied, (await h.RowsAsync(Orion))[^1].Trigger);
        Assert.Equal(("Comfort", "Pending", "Occupied"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State, h.Energy(Orion)!.Reason));
    }

    [Theory]
    [InlineData("Occupied")]
    [InlineData("Unknown")]
    public async Task AC4_vacancy_clock_is_reset_by_a_blip_between_ticks(string blip)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();
        await h.AdvanceAndRunAsync(50);

        // Occupied/Unknown and back to Vacant between two ticks (the store already shows Vacant again).
        h.Queue.Enqueue(new OccupancyInput(Orion, Enum.Parse<OccupancyState>(blip)));
        h.Queue.Enqueue(new OccupancyInput(Orion, OccupancyState.Vacant));
        await h.RunAsync();

        await h.AdvanceAndRunAsync(10); // t0 + 60: would have been Eco without the blip
        Assert.DoesNotContain(h.Publisher.Commands, c => c.Mode == IndicatorMode.Eco);

        // CR-I4-02: the drained Occupied/Unknown counts for the rule ⇒ a Comfort decision (no history before) at the blip.
        var first = Assert.Single(await h.RowsAsync(Orion));
        Assert.Equal((EnergyMode.Comfort, Enum.Parse<ModeTrigger>(blip)), (first.Mode, first.Trigger));

        await h.AdvanceAndRunAsync(50); // blip + 60
        Assert.Equal(IndicatorMode.Eco, h.Publisher.Last(Orion).Mode);
        Assert.Single(h.Publisher.Commands, c => c.Mode == IndicatorMode.Eco);
    }

    [Theory]
    [InlineData("Occupied")]
    [InlineData("Unknown")]
    public async Task CR_I4_02_blip_drained_in_one_wake_up_turns_an_Eco_room_to_Comfort_with_a_history_row(string blip)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);

        // Occupied/Unknown then Vacant arrive before the next wake-up; the store already shows Vacant again.
        h.Queue.Enqueue(new OccupancyInput(Orion, Enum.Parse<OccupancyState>(blip)));
        h.Queue.Enqueue(new OccupancyInput(Orion, OccupancyState.Vacant));
        await h.AdvanceAndRunAsync(1);

        var last = (await h.RowsAsync(Orion))[^1];
        Assert.Equal((EnergyMode.Comfort, Enum.Parse<ModeTrigger>(blip), CommandState.Pending), (last.Mode, last.Trigger, last.State));
        Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(Orion).Mode);
        Assert.Equal(("Comfort", last.CommandId), (h.Energy(Orion)!.Mode, h.Publisher.Last(Orion).CommandId));

        // Next wake-up without a blip: the room is Vacant again, but Eco waits for D (vacancy clock restarted at the blip).
        await h.AdvanceAndRunAsync(5);
        Assert.Equal(EnergyMode.Comfort, (await h.RowsAsync(Orion))[^1].Mode);
    }

    [Fact]
    public async Task CR_I4_05_production_D_600_s_decides_Eco_exactly_after_ten_minutes_of_vacancy()
    {
        await using var h = await EngineHarness.CreateAsync(new EnergyTimerOptions(), Orion);
        Assert.Equal((600, 300, 900), (h.Timers.EcoVacantDelaySeconds, h.Timers.EcoMinIntervalSeconds, h.Timers.EcoLookaheadSeconds));
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();

        while (h.Time.GetUtcNow() < EngineHarness.Start.AddSeconds(595))
        {
            await h.AdvanceAndRunAsync(5);
        }

        await h.AdvanceAndRunAsync(4.999);
        Assert.Empty(h.Publisher.Commands);

        await h.AdvanceAndRunAsync(0.001); // vacant for exactly D = 600 s
        var eco = Assert.Single(h.Publisher.Commands);
        Assert.Equal((IndicatorMode.Eco, IndicatorCommandTrigger.Rule), (eco.Mode, eco.Trigger));
        Assert.Equal("VacantNoBookingSoon", h.Energy(Orion)!.Reason);
    }

    [Fact]
    public async Task AC4_Unknown_switches_to_Comfort_at_once_and_never_to_Eco_while_Unknown()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);

        h.SetOccupancy(Orion, OccupancyState.Unknown);
        await h.RunAsync();
        Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(Orion).Mode);
        Assert.Equal(ModeTrigger.Unknown, (await h.RowsAsync(Orion))[^1].Trigger);
        Assert.Equal("SensorUnknown", h.Energy(Orion)!.Reason);

        for (var i = 0; i < 20; i++)
        {
            await h.AdvanceAndRunAsync(60);
        }

        Assert.Equal(EnergyMode.Comfort, (await h.RowsAsync(Orion))[^1].Mode);
        Assert.Equal(1, (await h.RowsAsync(Orion)).Count(r => r.Mode == EnergyMode.Eco));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // Unverified-flagged booking still holds Comfort (BR-024 v2 #3)
    public async Task AC3b_AC5_booking_in_progress_holds_Comfort_and_its_release_ends_the_hold(bool unverified)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Board.Booked(Orion, h.Time.GetUtcNow().AddHours(1), unverified);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();
        Assert.Equal((IndicatorMode.Comfort, "BookedNow"), (Assert.Single(h.Publisher.Commands).Mode, h.Energy(Orion)!.Reason));
        Assert.Equal(ModeTrigger.Booking, Assert.Single(await h.RowsAsync(Orion)).Trigger);

        await h.AdvanceAndRunAsync(120);
        Assert.DoesNotContain(h.Publisher.Commands, c => c.Mode == IndicatorMode.Eco);

        // Auto-release (US-011) ⇒ BookingChanged ⇒ no booking in progress; vacant ≥ D ⇒ Eco in the same wake-up.
        h.Board.Clear(Orion);
        h.Queue.Enqueue(new BookingInput(Orion));
        await h.RunAsync();
        Assert.Equal(IndicatorMode.Eco, h.Publisher.Last(Orion).Mode);
    }

    [Fact]
    public async Task AC3a_booking_within_L_preconditions_Comfort_with_next_start()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);
        var start = h.Time.GetUtcNow().AddSeconds(900 + 30);
        h.Board.Next(Orion, start);

        await h.RunAsync();
        Assert.Equal(IndicatorMode.Eco, h.Publisher.Last(Orion).Mode);
        Assert.Null(h.Energy(Orion)!.NextBookingStartUtc);

        await h.AdvanceAndRunAsync(30); // start − L reached
        Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(Orion).Mode);
        var energy = h.Energy(Orion)!;
        Assert.Equal(("BookingSoon", (DateTimeOffset?)start), (energy.Reason, energy.NextBookingStartUtc));
        Assert.Equal(ModeTrigger.Booking, (await h.RowsAsync(Orion))[^1].Trigger);
    }

    [Fact]
    public async Task AC6_anti_flapping_no_second_Eco_before_last_Eco_plus_M()
    {
        await using var h = await EngineHarness.CreateAsync(new EnergyTimerOptions { EcoVacantDelaySeconds = 60, EcoMinIntervalSeconds = 300, EcoLookaheadSeconds = 900 }, Orion);
        await GoEcoAsync(h);
        var firstEco = h.Time.GetUtcNow();

        await h.AdvanceAndRunAsync(10);
        h.SetOccupancy(Orion, OccupancyState.Occupied);
        await h.RunAsync();
        await h.AdvanceAndRunAsync(10);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();

        // Vacant ≥ D at firstEco + 80, but M holds until firstEco + 300.
        while (h.Time.GetUtcNow() < firstEco.AddSeconds(299))
        {
            await h.AdvanceAndRunAsync(Math.Min(20, (firstEco.AddSeconds(299) - h.Time.GetUtcNow()).TotalSeconds));
        }

        Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(Orion).Mode);
        Assert.Equal("VacantWaiting", h.Energy(Orion)!.Reason);

        await h.AdvanceAndRunAsync(1);
        Assert.Equal(IndicatorMode.Eco, h.Publisher.Last(Orion).Mode);
    }

    [Fact]
    public async Task Rooms_without_an_indicator_device_are_never_evaluated_or_commanded()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Occupancy.Set("atlas", OccupancyState.Vacant);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        for (var i = 0; i < 5; i++)
        {
            await h.AdvanceAndRunAsync(60);
        }

        Assert.All(h.Publisher.Commands, c => Assert.Equal(Orion, c.RoomId));
        Assert.Null(h.Energy("atlas"));
        Assert.Empty(await h.RowsAsync("atlas"));
    }

    [Fact]
    public async Task Startup_records_a_Comfort_decision_for_every_device_fed_room_while_occupancy_is_Unknown()
    {
        await using var h = await EngineHarness.CreateAsync();

        await h.RunAsync();

        Assert.Equal(["orion", "vega"], (await h.RowsAsync()).Select(r => r.RoomId).Order().ToArray());
        Assert.All(await h.RowsAsync(), r => Assert.Equal((EnergyMode.Comfort, ModeTrigger.Unknown), (r.Mode, r.Trigger)));
        Assert.Equal(2, h.Publisher.Commands.Count);
    }

    // ---------- ET-03: retries, timeout, offline (US-021-AC2/AC3) ----------

    [Fact]
    public async Task AC2_two_retries_with_identical_command_then_Unconfirmed_no_acknowledgement_after_15_s()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync(); // startup Unknown ⇒ Comfort, attempt 1

        await h.AdvanceAndRunAsync(4.999);
        Assert.Single(h.Publisher.Commands);
        await h.AdvanceAndRunAsync(0.001); // +5 s
        await h.AdvanceAndRunAsync(5); // +10 s
        Assert.Equal([1, 2, 3], h.Publisher.Commands.Select(c => c.Attempt).ToArray());
        Assert.Single(h.Publisher.Commands.Select(c => (c.CommandId, c.IssuedAtUtc, c.ExpiresAtUtc, c.Mode)).Distinct());
        Assert.Equal("Pending", h.Energy(Orion)!.State);

        await h.AdvanceAndRunAsync(4.999);
        Assert.Equal("Pending", h.Energy(Orion)!.State);
        await h.AdvanceAndRunAsync(0.001); // +15 s
        Assert.Equal(3, h.Publisher.Commands.Count);
        Assert.Equal(("Unconfirmed", "NoAcknowledgement"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
        var row = Assert.Single(await h.RowsAsync(Orion));
        Assert.Equal((CommandState.Unconfirmed, UnconfirmedReason.NoAcknowledgement, 3), (row.State, row.UnconfirmedReason, row.Attempts));

        await h.AdvanceAndRunAsync(60);
        Assert.Equal(3, h.Publisher.Commands.Count);
    }

    [Fact]
    public async Task AC3_offline_device_gets_no_publish_and_is_Unconfirmed_device_offline_immediately()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Devices.SetConnection(Orion, DeviceConnection.Offline);

        await h.RunAsync();

        Assert.Empty(h.Publisher.Commands);
        var energy = h.Energy(Orion)!;
        Assert.Equal(("Comfort", "Unconfirmed", "DeviceOffline", "SensorUnknown"), (energy.Mode, energy.State, energy.UnconfirmedReason, energy.Reason));
        Assert.Equal(0, Assert.Single(await h.RowsAsync(Orion)).Attempts);
    }

    [Fact]
    public async Task Offline_is_checked_again_before_every_retry()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        Assert.Single(h.Publisher.Commands);

        h.Devices.SetConnection(Orion, DeviceConnection.Offline);
        await h.AdvanceAndRunAsync(5);

        Assert.Single(h.Publisher.Commands);
        Assert.Equal(("Unconfirmed", "DeviceOffline"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
        Assert.Equal(1, Assert.Single(await h.RowsAsync(Orion)).Attempts);
    }

    [Fact]
    public async Task Device_not_seen_since_start_is_not_offline_and_broker_unavailable_attempts_still_count()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Devices.SetConnection(Orion, DeviceConnection.Unknown);
        h.Publisher.Outcome = IndicatorPublishOutcome.BrokerUnavailable;

        await h.RunAsync();
        await h.AdvanceAndRunAsync(5);
        await h.AdvanceAndRunAsync(5);
        await h.AdvanceAndRunAsync(5);

        Assert.Equal(3, h.Publisher.Commands.Count);
        Assert.Equal(("Unconfirmed", "NoAcknowledgement"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
    }

    // ---------- ET-04: acks (US-021-AC1/AC4/AC5) ----------

    [Fact]
    public async Task AC1_completed_ack_confirms_with_backend_receipt_time_and_stops_retries()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var command = Assert.Single(h.Publisher.Commands);

        h.Time.Advance(TimeSpan.FromSeconds(2));
        var ack = h.Ack(command, IndicatorAckResult.Completed);
        await h.RunAsync();

        var energy = h.Energy(Orion)!;
        Assert.Equal(("Comfort", "Confirmed", (DateTimeOffset?)ack.ReceivedAtUtc), (energy.Mode, energy.State, energy.ConfirmedAtUtc));
        Assert.Null(energy.UnconfirmedReason);
        await h.AdvanceAndRunAsync(30);
        Assert.Single(h.Publisher.Commands);
    }

    [Fact]
    public async Task Accepted_ack_keeps_Pending_and_the_timeout_still_applies()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        h.Ack(h.Publisher.Last(Orion), IndicatorAckResult.Accepted);
        await h.RunAsync();
        Assert.Equal("Pending", h.Energy(Orion)!.State);

        await h.AdvanceAndRunAsync(5);
        Assert.Equal(2, h.Publisher.Commands.Count);
    }

    [Fact]
    public async Task Completed_ack_with_a_different_indicator_mode_is_ignored()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();

        h.Ack(h.Publisher.Last(Orion), IndicatorAckResult.Completed, mode: "eco");
        await h.RunAsync();

        Assert.Equal("Pending", h.Energy(Orion)!.State);
        Assert.Contains(h.Logs.Entries, e => e.Contains("ack_mode_mismatch", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Rejected")]
    [InlineData("Failed")]
    [InlineData("Expired")]
    public async Task AC4_negative_ack_is_final_Unconfirmed_with_that_reason_and_no_retry(string result)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();

        h.Ack(h.Publisher.Last(Orion), Enum.Parse<IndicatorAckResult>(result), mode: "comfort");
        await h.RunAsync();
        await h.AdvanceAndRunAsync(30);

        Assert.Equal(("Unconfirmed", result), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
        Assert.Single(h.Publisher.Commands);
    }

    [Theory]
    [InlineData(false, "NoAcknowledgement")]
    [InlineData(true, "DeviceOffline")]
    public async Task AC4_late_completed_ack_after_no_ack_or_offline_is_ConfirmedLate(bool offlineBeforeRetry, string reason)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var command = h.Publisher.Last(Orion);
        if (offlineBeforeRetry)
        {
            h.Devices.SetConnection(Orion, DeviceConnection.Offline);
        }

        for (var i = 0; i < 3; i++)
        {
            await h.AdvanceAndRunAsync(5);
        }

        Assert.Equal(("Unconfirmed", reason), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));

        await h.AdvanceAndRunAsync(3);
        var ack = h.Ack(command, IndicatorAckResult.Completed);
        await h.RunAsync();

        var energy = h.Energy(Orion)!;
        Assert.Equal(("ConfirmedLate", reason, (DateTimeOffset?)ack.ReceivedAtUtc), (energy.State, energy.UnconfirmedReason, energy.ConfirmedAtUtc));
    }

    [Fact]
    public async Task Completed_after_a_negative_ack_is_a_conflict_and_ignored()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var command = h.Publisher.Last(Orion);
        h.Ack(command, IndicatorAckResult.Rejected, mode: "comfort");
        await h.RunAsync();

        h.Ack(command, IndicatorAckResult.Completed);
        await h.RunAsync();

        Assert.Equal(("Unconfirmed", "Rejected"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
        Assert.Contains(h.Logs.Entries, e => e.Contains("ack_conflict", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A04_unknown_command_and_ack_from_another_device_are_discarded_as_unknown_command()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var command = h.Publisher.Last(Orion);

        h.AckFor(Guid.NewGuid(), Orion, "sim-orion-01", IndicatorAckResult.Completed, "comfort");
        h.Ack(command, IndicatorAckResult.Completed, deviceId: "sim-lyra-01");
        await h.RunAsync();

        Assert.Equal("Pending", h.Energy(Orion)!.State);
        Assert.Equal(2, h.Logs.Entries.Count(e => e.Contains("unknown_command", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AC5_new_decision_supersedes_a_pending_command_and_its_acks_are_ignored()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        var eco = await GoEcoAsync(h, confirm: false);

        h.SetOccupancy(Orion, OccupancyState.Occupied);
        await h.RunAsync();
        var comfort = h.Publisher.Last(Orion);
        Assert.Equal(IndicatorMode.Comfort, comfort.Mode);

        h.Ack(eco, IndicatorAckResult.Completed); // late ack for the superseded Eco command
        await h.RunAsync();

        var rows = await h.RowsAsync(Orion);
        Assert.Equal((CommandState.Superseded, eco.CommandId), (rows[0].State, rows[0].CommandId));
        Assert.Equal(("Comfort", "Pending"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State));
        Assert.Contains(h.Logs.Entries, e => e.Contains("ack_superseded", StringComparison.Ordinal));

        await h.AdvanceAndRunAsync(5); // only the latest command is retried
        Assert.Equal((comfort.CommandId, 2), (h.Publisher.Last(Orion).CommandId, h.Publisher.Last(Orion).Attempt));
        Assert.Single(h.Publisher.Commands, c => c.CommandId == eco.CommandId);
    }

    [Fact]
    public async Task Duplicate_completed_ack_is_idempotent()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var command = h.Publisher.Last(Orion);
        var first = h.Ack(command, IndicatorAckResult.Completed);
        await h.RunAsync();

        await h.AdvanceAndRunAsync(4);
        h.Ack(command, IndicatorAckResult.Completed, duplicate: true);
        await h.RunAsync();

        Assert.Equal(("Confirmed", (DateTimeOffset?)first.ReceivedAtUtc), (h.Energy(Orion)!.State, h.Energy(Orion)!.ConfirmedAtUtc));
    }

    // ---------- ET-05: resync (US-021-AC6) ----------

    [Fact]
    public async Task AC6a_device_back_online_after_offline_Unconfirmed_gets_a_resync_command()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Devices.SetConnection(Orion, DeviceConnection.Offline);
        await h.RunAsync();
        Assert.Equal("DeviceOffline", h.Energy(Orion)!.UnconfirmedReason);

        h.Devices.SetConnection(Orion, DeviceConnection.Online);
        await h.AdvanceAndRunAsync(5);

        var resync = Assert.Single(h.Publisher.Commands);
        Assert.Equal((IndicatorMode.Comfort, IndicatorCommandTrigger.Resync, 1), (resync.Mode, resync.Trigger, resync.Attempt));
        Assert.Equal(ModeTrigger.Resync, (await h.RowsAsync(Orion))[^1].Trigger);

        h.Ack(resync, IndicatorAckResult.Completed);
        await h.RunAsync();
        Assert.Equal(("Comfort", "Confirmed"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State));
    }

    [Theory]
    [InlineData("comfort")] // device reboot ⇒ boots in comfort
    [InlineData("unknown")]
    public async Task AC6b_reported_indicator_mode_different_from_desired_triggers_resync_with_30_s_guard(string reported)
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);

        h.Time.Advance(TimeSpan.FromSeconds(5));
        h.Devices.Report(Orion, reported, h.Time.GetUtcNow());
        await h.RunAsync();
        var resync = h.Publisher.Last(Orion);
        Assert.Equal((IndicatorMode.Eco, IndicatorCommandTrigger.Resync), (resync.Mode, resync.Trigger));
        var resyncAt = h.Time.GetUtcNow();

        // Never acked ⇒ Unconfirmed at +15 s; the device keeps reporting the wrong mode.
        for (var i = 0; i < 3; i++)
        {
            await h.AdvanceAndRunAsync(5);
        }

        h.Devices.Report(Orion, reported, h.Time.GetUtcNow().AddMilliseconds(1));
        await h.AdvanceAndRunAsync(1);
        await h.AdvanceAndRunAsync(13); // resyncAt + 29 s
        Assert.Equal(resync.CommandId, h.Publisher.Last(Orion).CommandId);

        await h.AdvanceAndRunAsync(1); // resyncAt + 30 s
        Assert.Equal(resyncAt.AddSeconds(30), h.Time.GetUtcNow());
        Assert.NotEqual(resync.CommandId, h.Publisher.Last(Orion).CommandId);
        Assert.Equal(IndicatorCommandTrigger.Resync, h.Publisher.Last(Orion).Trigger);
    }

    [Fact]
    public async Task Reported_mode_equal_to_desired_needs_no_resync()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await GoEcoAsync(h);
        var count = h.Publisher.Commands.Count;

        h.Time.Advance(TimeSpan.FromSeconds(1));
        h.Devices.Report(Orion, "eco", h.Time.GetUtcNow());
        await h.AdvanceAndRunAsync(60);

        Assert.Equal(count, h.Publisher.Commands.Count);
    }

    [Fact]
    public async Task Online_device_that_never_acks_does_not_loop()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        h.Devices.Report(Orion, "comfort", h.Time.GetUtcNow());

        for (var i = 0; i < 30; i++)
        {
            await h.AdvanceAndRunAsync(5);
        }

        Assert.Equal(3, h.Publisher.Commands.Count);
        Assert.Equal(("Unconfirmed", "NoAcknowledgement"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
    }

    // ---------- ET-06: restart (US-020-AC8) ----------

    [Fact]
    public async Task AC8_rows_survive_restart_and_startup_Unknown_turns_an_Eco_room_to_Comfort()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        var eco = await GoEcoAsync(h);

        h.Restart();
        h.Occupancy.Set(Orion, OccupancyState.Unknown); // occupancy is Unknown/Stale after every backend start
        await h.AdvanceAndRunAsync(1);

        var rows = await h.RowsAsync(Orion);
        Assert.Equal(2, rows.Count);
        Assert.Equal((eco.CommandId, CommandState.Confirmed), (rows[0].CommandId, rows[0].State));
        Assert.NotNull(rows[0].ConfirmedAtUtc);
        Assert.Equal((EnergyMode.Comfort, ModeTrigger.Unknown), (rows[1].Mode, rows[1].Trigger));
        Assert.Equal(("Comfort", "Pending", "SensorUnknown"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State, h.Energy(Orion)!.Reason));
    }

    [Fact]
    public async Task Pending_command_continues_its_retries_after_restart()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();
        var first = Assert.Single(h.Publisher.Commands);

        await h.AdvanceAndRunAsync(3);
        h.Restart();
        await h.RunAsync();
        Assert.Single(h.Publisher.Commands);
        Assert.Equal("Pending", h.Energy(Orion)!.State);

        await h.AdvanceAndRunAsync(2); // LastAttemptAt + 5 s
        var retry = h.Publisher.Last(Orion);
        Assert.Equal((first.CommandId, first.IssuedAtUtc, first.ExpiresAtUtc, 2), (retry.CommandId, retry.IssuedAtUtc, retry.ExpiresAtUtc, retry.Attempt));
    }

    [Fact]
    public async Task Pending_command_past_expiry_becomes_Unconfirmed_no_acknowledgement_at_restart()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        await h.RunAsync();

        h.Restart();
        await h.AdvanceAndRunAsync(21);

        Assert.Single(h.Publisher.Commands);
        Assert.Equal(("Unconfirmed", "NoAcknowledgement"), (h.Energy(Orion)!.State, h.Energy(Orion)!.UnconfirmedReason));
    }

    [Fact]
    public async Task Anti_flapping_base_M_is_restored_from_the_persisted_Eco_row()
    {
        await using var h = await EngineHarness.CreateAsync(new EnergyTimerOptions { EcoVacantDelaySeconds = 60, EcoMinIntervalSeconds = 300, EcoLookaheadSeconds = 900 }, Orion);
        await GoEcoAsync(h);
        var firstEco = (await h.RowsAsync(Orion))[0].DecidedAtUtc;
        h.SetOccupancy(Orion, OccupancyState.Occupied);
        await h.AdvanceAndRunAsync(10);

        h.Restart();
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.AdvanceAndRunAsync(10);
        await h.AdvanceAndRunAsync(60); // vacant ≥ D, but inside M
        Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(Orion).Mode);

        h.Time.Advance(firstEco.AddSeconds(300) - h.Time.GetUtcNow());
        await h.RunAsync();
        Assert.Equal(IndicatorMode.Eco, h.Publisher.Last(Orion).Mode);
    }

    // ---------- Review corrections ITER-04 c2 ----------

    [Fact]
    public async Task CR_I4_01_failed_first_save_on_a_fresh_database_is_recovered_without_concurrency_errors()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Saves.FailNext = 1;

        await Assert.ThrowsAsync<DbUpdateException>(h.RunAsync); // startup Comfort decision: the save fails
        Assert.Empty(await h.RowsAsync());
        Assert.Empty(h.Publisher.Commands); // never published before commit
        Assert.Null(h.Energy(Orion));

        await h.AdvanceAndRunAsync(1); // recovers: decides again from the committed (empty) state
        var row = Assert.Single(await h.RowsAsync(Orion));
        var command = Assert.Single(h.Publisher.Commands);
        Assert.Equal((row.CommandId, CommandState.Pending, 1), (command.CommandId, row.State, row.Attempts));
        Assert.Equal(("Comfort", "Pending"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State));

        // Retries update the committed row (an unsaved in-memory row would throw DbUpdateConcurrencyException here).
        await h.AdvanceAndRunAsync(5);
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.AdvanceAndRunAsync(1);
        await h.AdvanceAndRunAsync(60);

        var rows = await h.RowsAsync(Orion);
        Assert.Equal([(EnergyMode.Comfort, CommandState.Superseded, 2), (EnergyMode.Eco, CommandState.Pending, 1)], rows.Select(r => (r.Mode, r.State, r.Attempts)).ToArray());
        Assert.Equal(("Eco", "Pending"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State)); // board == history
        Assert.Equal(rows[^1].CommandId, h.Publisher.Last(Orion).CommandId);
        Assert.DoesNotContain(h.Logs.Entries, e => e.Contains("Concurrency", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CR_I4_01_failed_save_after_a_decision_on_an_existing_history_keeps_board_and_history_equal()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        var eco = await GoEcoAsync(h);

        h.Saves.FailNext = 1;
        h.SetOccupancy(Orion, OccupancyState.Occupied);
        await Assert.ThrowsAsync<DbUpdateException>(h.RunAsync); // supersede + Comfort decision not committed
        Assert.Equal(eco.CommandId, h.Publisher.Last(Orion).CommandId);

        await h.AdvanceAndRunAsync(1); // reload: Eco (Confirmed) is the committed latest ⇒ Comfort decided again
        var rows = await h.RowsAsync(Orion);
        Assert.Equal([(EnergyMode.Eco, CommandState.Confirmed), (EnergyMode.Comfort, CommandState.Pending)], rows.Select(r => (r.Mode, r.State)).ToArray());
        Assert.Equal((rows[^1].CommandId, IndicatorMode.Comfort), (h.Publisher.Last(Orion).CommandId, h.Publisher.Last(Orion).Mode));
        Assert.Equal(("Comfort", "Pending", "Occupied"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State, h.Energy(Orion)!.Reason));
    }

    [Fact]
    public async Task CR_I4_03_slow_broker_does_not_serialise_publishes_and_Comfort_reaction_stays_within_5_s()
    {
        string[] rooms = ["cygnus", "lyra", "nova", "orion", "polaris", "vega"];
        await using var h = await EngineHarness.CreateAsync(null, rooms);
        foreach (var room in rooms)
        {
            h.SetOccupancy(room, OccupancyState.Vacant);
        }

        await h.RunAsync();
        await h.AdvanceAndRunAsync(60);
        Assert.Equal(6, h.Publisher.Commands.Count(c => c.Mode == IndicatorMode.Eco));

        // Broker PUBACK takes 2 s per publish: sequentially 6 × 2 s = 12 s.
        h.Publisher.Latency = TimeSpan.FromSeconds(2);
        h.SetAllOccupancy(OccupancyState.Occupied);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        await h.AdvanceAndRunAsync(1);
        stopwatch.Stop();

        Assert.All(rooms, room => Assert.Equal(IndicatorMode.Comfort, h.Publisher.Last(room).Mode));
        Assert.All(rooms, room => Assert.Equal("Comfort", h.Energy(room)!.Mode));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"wake-up took {stopwatch.Elapsed}");
        Assert.Equal(6, h.Publisher.MaxConcurrent);
        Assert.DoesNotContain(h.Logs.Entries, e => e.Contains("not published", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CR_I4_03_hung_publish_is_cut_at_the_wake_up_budget_and_still_counts_as_an_attempt()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);
        h.Publisher.Hang = true;

        var run = h.RunAsync();
        while (h.Publisher.Commands.Count == 0)
        {
            Assert.False(run.IsCompleted);
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        h.Time.Advance(EnergyEngine.PublishBudget - TimeSpan.FromMilliseconds(1));
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(run.IsCompleted); // still waiting for the hung PUBACK just before the cap

        h.Time.Advance(TimeSpan.FromMilliseconds(1));
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var row = Assert.Single(await h.RowsAsync(Orion));
        Assert.Equal((CommandState.Pending, 1), (row.State, row.Attempts));
        Assert.Contains(h.Logs.Entries, e => e.Contains("not published", StringComparison.Ordinal) && e.Contains("BrokerUnavailable", StringComparison.Ordinal));

        // Lifecycle unchanged: retried 5 s after the attempt.
        h.Publisher.Hang = false;
        h.Time.Advance(row.LastAttemptAtUtc!.Value.AddSeconds(5) - h.Time.GetUtcNow());
        await h.RunAsync();
        Assert.Equal([1, 2], h.Publisher.Commands.Select(c => c.Attempt).ToArray());
    }

    [Fact]
    public async Task SEC_I4_02_dropped_inputs_are_counted_and_warned_rate_limited()
    {
        await using var h = await EngineHarness.CreateAsync(null, Orion);

        // CR-I4-12: the counter is published on the module meter "SpacePulse.Energy" (static instrument, other tests may
        // also add to it ⇒ lower bound only).
        long measuredBookingDrops = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == "SpacePulse.Energy" && instrument.Name == "energy_inputs_dropped_total")
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key == "kind" && (string?)tag.Value == "booking")
                {
                    Interlocked.Add(ref measuredBookingDrops, value);
                }
            }
        });
        listener.Start();

        for (var i = 0; i < EnergyInputQueue.Capacity + 3; i++)
        {
            h.Queue.Enqueue(new BookingInput(Orion));
        }

        Assert.Equal(3, h.Queue.DroppedTotal);
        Assert.Single(h.Logs.Entries, e => e.Contains("Energy input queue full", StringComparison.Ordinal));

        h.Time.Advance(EnergyInputQueue.WarningInterval);
        h.Queue.Enqueue(new BookingInput(Orion));
        Assert.Equal(4, h.Queue.DroppedTotal);
        var warnings = h.Logs.Entries.Where(e => e.Contains("Energy input queue full", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Contains("3 input(s) dropped", warnings[1], StringComparison.Ordinal); // 2 suppressed + this one
        Assert.True(Interlocked.Read(ref measuredBookingDrops) >= 4, $"measured {measuredBookingDrops}");

        await h.RunAsync(); // the engine still drains and runs
        Assert.Single(h.Publisher.Commands);
    }

    private static async Task<IndicatorCommand> GoEcoAsync(EngineHarness h, bool confirm = true)
    {
        h.SetOccupancy(Orion, OccupancyState.Vacant);
        await h.RunAsync();
        await h.AdvanceAndRunAsync(h.Timers.EcoVacantDelaySeconds);
        var eco = h.Publisher.Last(Orion);
        Assert.Equal(IndicatorMode.Eco, eco.Mode);
        if (confirm)
        {
            h.Time.Advance(TimeSpan.FromMilliseconds(500));
            h.Ack(eco, IndicatorAckResult.Completed);
            await h.RunAsync();
            Assert.Equal(("Eco", "Confirmed"), (h.Energy(Orion)!.Mode, h.Energy(Orion)!.State));
        }

        return eco;
    }
}
