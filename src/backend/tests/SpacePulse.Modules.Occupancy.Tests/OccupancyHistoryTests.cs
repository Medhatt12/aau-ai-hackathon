using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary><see cref="IOccupancyHistory"/> over the persisted evidence log (design §3.4; OT-09 integration, BT-27 Occupancy part).</summary>
public sealed class OccupancyHistoryTests
{
    private static readonly DateTimeOffset From = At(9, 50);
    private static readonly DateTimeOffset To = At(10, 10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Room_without_sensor_has_no_coverage_and_Unknown_at_end()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(10, 10, 10));

        var summary = await host.History().GetWindowSummaryAsync("atlas", From, To, Ct);

        Assert.False(summary.HasSensor);
        Assert.Equal(0, summary.KnownCoverage);
        Assert.False(summary.EverOccupied);
        Assert.Null(summary.FirstOccupiedReceivedAtUtc);
        Assert.Equal(OccupancyState.Unknown, summary.StateAtEnd);
        Assert.Empty(summary.QualityFlags);
    }

    [Fact]
    public async Task Vacant_log_through_the_window_is_fully_covered_and_vacant_at_end()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(9, 40));
        await RecordVacantEvery5sAsync(host, At(9, 49, 40), To);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.True(summary.HasSensor);
        Assert.Equal(1.0, summary.KnownCoverage, 9);
        Assert.False(summary.EverOccupied);
        Assert.Equal(OccupancyState.Vacant, summary.StateAtEnd);
        Assert.Empty(summary.QualityFlags);
        Assert.Equal("orion", summary.RoomId);
        Assert.Equal(From, summary.FromUtc);
        Assert.Equal(To, summary.ToUtc);
    }

    [Fact]
    public async Task Release_QueuedOccupiedDeliveredAfterGrace_Unverified_evidence()
    {
        // BT-27 (Occupancy part, ARCH-DEC-ITER02-21b): Vacant rows until 10:09:45, gap, then an Occupied message with
        // deviceTime 10:09:55 received at 10:10:21 (queued during an outage) ⇒ LateOccupied, no presence.
        await using var host = await OccupancyTestHost.CreateAsync(now: At(9, 40));
        await RecordVacantEvery5sAsync(host, At(9, 49, 40), At(10, 9, 45));
        host.Time.SetUtcNow(At(10, 10, 21));
        await host.Ingestion.RecordObservationAsync(
            new OccupancyObservation("sim-orion-01", "orion", OccupancyTestHost.Boot, OccupancyState.Occupied, At(10, 10, 21), At(10, 9, 55), At(10, 10, 21), ClockSkew: true, Late: false),
            Ct);
        host.Time.SetUtcNow(At(10, 10, 26));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.Equal(["LateOccupied"], summary.QualityFlags);
        Assert.False(summary.EverOccupied);
        Assert.Null(summary.FirstOccupiedReceivedAtUtc);
        Assert.Equal(OccupancyState.Vacant, summary.StateAtEnd);
    }

    [Fact]
    public async Task Presence_is_reported_with_the_backend_receive_time()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(9, 40));
        await RecordVacantEvery5sAsync(host, At(9, 49, 40), At(10, 3, 55));
        host.Time.SetUtcNow(At(10, 4));
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied, eventAt: At(10, 3, 58)), Ct);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.True(summary.EverOccupied);
        Assert.Equal(At(10, 4), summary.FirstOccupiedReceivedAtUtc);
    }

    [Fact]
    public async Task Reboot_is_detected_against_the_last_row_long_before_the_window()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(7, 0));
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant), Ct); // boot A at 07:00
        host.Time.SetUtcNow(At(9, 40));
        var bootB = Guid.NewGuid();
        await RecordVacantEvery5sAsync(host, At(9, 50), To, bootB);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.Equal(["Reboot"], summary.QualityFlags);
    }

    [Fact]
    public async Task Rejected_and_out_of_order_rows_in_the_window_flag_OutOfOrder()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(9, 40));
        await RecordVacantEvery5sAsync(host, At(9, 49, 40), To);
        await host.Ingestion.RecordQualityIncidentAsync(new QualityIncident("sim-orion-01", "orion", OccupancyTestHost.Boot, At(10, 5, 1), "out_of_order"), Ct);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.Equal(["OutOfOrder"], summary.QualityFlags);
    }

    [Fact]
    public async Task Offline_inside_the_window_lowers_coverage()
    {
        await using var host = await OccupancyTestHost.CreateAsync(now: At(9, 40));
        await RecordVacantEvery5sAsync(host, At(9, 49, 40), At(10, 0));
        await host.Ingestion.RecordDeviceOfflineAsync(new DeviceOfflineNotice("sim-orion-01", "orion", OccupancyTestHost.Boot, At(10, 0, 2)), Ct);
        await RecordVacantEvery5sAsync(host, At(10, 5, 2), To);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.Equal(1 - (300.0 / 1200), summary.KnownCoverage, 9);
        Assert.Empty(summary.QualityFlags);
    }

    [Fact]
    public async Task Configured_stale_threshold_is_used_for_coverage()
    {
        await using var host = await OccupancyTestHost.CreateAsync(
            now: At(9, 40),
            settings: new Dictionary<string, string?> { ["SpacePulse:Timers:StaleThresholdSeconds"] = "15" });
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant, receivedAt: At(10, 0)), Ct);
        host.Time.SetUtcNow(At(10, 10, 5));

        var summary = await host.History().GetWindowSummaryAsync("orion", From, To, Ct);

        Assert.Equal(15.0 / 1200, summary.KnownCoverage, 9);
    }

    private static async Task RecordVacantEvery5sAsync(OccupancyTestHost host, DateTimeOffset first, DateTimeOffset last, Guid? bootId = null)
    {
        for (var t = first; t <= last; t = t.AddSeconds(5))
        {
            await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant, eventAt: t, receivedAt: t, bootId: bootId), Ct);
        }
    }

    private static DateTimeOffset At(int hour, int minute, int second = 0) => new(2026, 12, 1, hour, minute, second, TimeSpan.Zero);
}
