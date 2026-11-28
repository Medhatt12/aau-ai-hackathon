using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using SpacePulse.Modules.Occupancy.Infrastructure;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary>US-008-AC1…AC6 at module level (OT-04, OT-05, OT-07, OT-08 module part), SR-OCC-02/03/04, design §3.1–§3.3.</summary>
public sealed class OccupancyStateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Startup_every_sensor_room_is_Unknown_Stale_with_evidence_class_and_no_times()
    {
        await using var host = await OccupancyTestHost.CreateAsync();

        foreach (var sensor in OccupancyTestHost.SeedSensors)
        {
            Assert.Equal(
                new RoomOccupancyDto(sensor.RoomId, OccupancyState.Unknown, UnknownReason.Stale, "SIMULATED", null, null),
                host.Queries.GetCurrent(sensor.RoomId));
        }

        Assert.Empty(host.Events.All);
    }

    [Fact]
    public async Task Atlas_AlwaysUnknownNoSensor()
    {
        // US-008-AC6: Atlas has no device in the registry ⇒ permanently Unknown/NoSensor, no evidence class, no times.
        await using var host = await OccupancyTestHost.CreateAsync();
        var expected = new RoomOccupancyDto("atlas", OccupancyState.Unknown, UnknownReason.NoSensor, null, null, null);
        Assert.Equal(expected, host.Queries.GetCurrent("atlas"));

        await host.Ingestion.RecordObservationAsync(host.Observation("atlas", OccupancyState.Occupied) with { DeviceId = "sim-atlas-01" }, Ct);
        await host.Ingestion.RecordDeviceOfflineAsync(new DeviceOfflineNotice("sim-atlas-01", "atlas", OccupancyTestHost.Boot, host.Time.GetUtcNow()), Ct);
        host.Time.Advance(TimeSpan.FromMinutes(5));
        await host.Sweeper.RunOnceAsync(Ct);

        Assert.Equal(expected, host.Queries.GetCurrent("atlas"));
        Assert.Empty(await host.RowsAsync());
        Assert.Empty(host.Events.All);
    }

    [Fact]
    public async Task Occupied_message_sets_Occupied_within_one_second_and_publishes_one_event()
    {
        // US-008-AC1 (OT-04)
        await using var host = await OccupancyTestHost.CreateAsync();
        var now = host.Time.GetUtcNow();
        var eventAt = now.AddSeconds(-1);
        var stopwatch = Stopwatch.StartNew();

        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied, eventAt: eventAt), Ct);
        var current = host.Queries.GetCurrent("orion");
        stopwatch.Stop();

        Assert.Equal(new RoomOccupancyDto("orion", OccupancyState.Occupied, null, "SIMULATED", eventAt, now), current);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.Elapsed}");
        var published = Assert.Single(host.Events.All);
        Assert.Equal(new RoomOccupancyUpdated(current, StateChanged: true), published);
    }

    [Fact]
    public async Task Device_sent_unknown_is_Unknown_SensorUnknown_and_a_following_Vacant_sets_Vacant()
    {
        // US-008-AC3 (OT-04) + SR-OCC-03: Unknown is never mapped to Vacant.
        await using var host = await OccupancyTestHost.CreateAsync();

        await host.Ingestion.RecordObservationAsync(host.Observation("vega", OccupancyState.Unknown), Ct);
        Assert.Equal((OccupancyState.Unknown, UnknownReason.SensorUnknown), State(host.Queries.GetCurrent("vega")));

        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.Ingestion.RecordObservationAsync(host.Observation("vega", OccupancyState.Vacant), Ct);

        var current = host.Queries.GetCurrent("vega");
        Assert.Equal((OccupancyState.Vacant, (UnknownReason?)null), State(current));
        Assert.Equal(host.Time.GetUtcNow(), current.ReceivedAtUtc);
        Assert.Equal(
            [(OccupancyState.Unknown, UnknownReason.SensorUnknown, true), (OccupancyState.Vacant, null, true)],
            host.Events.For("vega").Select(e => (e.Occupancy.State, e.Occupancy.UnknownReason, e.StateChanged)));
    }

    [Fact]
    public async Task Same_state_again_still_publishes_with_StateChanged_false()
    {
        // Presence check-in needs every Occupied receipt; the board shows "last updated" (design §3.2 step 5).
        await using var host = await OccupancyTestHost.CreateAsync();
        await host.Ingestion.RecordObservationAsync(host.Observation("lyra", OccupancyState.Occupied), Ct);
        host.Time.Advance(TimeSpan.FromSeconds(5));

        await host.Ingestion.RecordObservationAsync(host.Observation("lyra", OccupancyState.Occupied), Ct);

        Assert.Equal([true, false], host.Events.For("lyra").Select(e => e.StateChanged));
        Assert.Equal(host.Time.GetUtcNow(), host.Events.For("lyra")[^1].Occupancy.ReceivedAtUtc);
    }

    [Fact]
    public async Task Occupancy_31sWithoutTelemetry_Unknown()
    {
        // US-008-AC2 (OT-05): staleness on read — 30 s known, anything beyond Unknown/Stale (never Vacant); times kept.
        await using var host = await OccupancyTestHost.CreateAsync();
        var received = host.Time.GetUtcNow();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant), Ct);

        host.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal((OccupancyState.Vacant, (UnknownReason?)null), State(host.Queries.GetCurrent("orion")));

        host.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), State(host.Queries.GetCurrent("orion")));

        host.Time.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromMilliseconds(1)); // 31 s
        var current = host.Queries.GetCurrent("orion");
        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), State(current));
        Assert.Equal(received, current.ReceivedAtUtc);
        Assert.Equal(received, current.LastUpdatedUtc);
        Assert.Equal("SIMULATED", current.EvidenceClass);
    }

    [Fact]
    public async Task Sweeper_publishes_exactly_one_event_per_stale_transition()
    {
        // OT-05
        await using var host = await OccupancyTestHost.CreateAsync();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied), Ct);

        host.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));

        host.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));
        host.Time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));

        // fresh telemetry ⇒ known again ⇒ the next stale transition is pushed once more
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant), Ct);
        host.Time.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(1, await host.Sweeper.RunOnceAsync(Ct));

        Assert.Equal(
            [(OccupancyState.Occupied, null, true), (OccupancyState.Unknown, UnknownReason.Stale, true), (OccupancyState.Vacant, null, true), (OccupancyState.Unknown, UnknownReason.Stale, true)],
            host.Events.For("orion").Select(e => (e.Occupancy.State, e.Occupancy.UnknownReason, e.StateChanged)));
        Assert.Equal(2, (await host.RowsAsync()).Count); // staleness never writes rows
    }

    [Fact]
    public async Task Sweeper_ignores_rooms_that_never_had_telemetry()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        host.Time.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Empty(host.Events.All);
    }

    [Fact]
    public async Task Older_event_time_is_ignored_and_stored_as_out_of_order()
    {
        // US-008-AC5 (OT-07): strictly older timestamp than the last accepted ⇒ ignored, state unchanged, no event.
        await using var host = await OccupancyTestHost.CreateAsync();
        var t = host.Time.GetUtcNow();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied, eventAt: t), Ct);
        host.Time.Advance(TimeSpan.FromSeconds(2));

        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant, eventAt: t.AddSeconds(-1)), Ct);

        var current = host.Queries.GetCurrent("orion");
        Assert.Equal(OccupancyState.Occupied, current.State);
        Assert.Equal(t, current.ReceivedAtUtc);
        Assert.Single(host.Events.All);
        var row = (await host.RowsAsync())[^1];
        Assert.False(row.Applied);
        Assert.True(row.OutOfOrder);
        Assert.False(row.Late);
        Assert.Equal(OccupancyState.Vacant, row.State);
    }

    [Fact]
    public async Task Equal_event_time_is_applied()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        var t = host.Time.GetUtcNow();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied, eventAt: t), Ct);
        host.Time.Advance(TimeSpan.FromSeconds(1));

        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant, eventAt: t), Ct);

        Assert.Equal(OccupancyState.Vacant, host.Queries.GetCurrent("orion").State);
        Assert.All(await host.RowsAsync(), r => Assert.True(r.Applied));
    }

    [Fact]
    public async Task Late_observation_is_stored_but_never_applied()
    {
        await using var host = await OccupancyTestHost.CreateAsync();

        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied, late: true, clockSkew: true), Ct);

        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), State(host.Queries.GetCurrent("orion")));
        Assert.Empty(host.Events.All);
        var row = Assert.Single(await host.RowsAsync());
        Assert.True(row.Late);
        Assert.True(row.ClockSkew);
        Assert.False(row.Applied);
        Assert.False(row.OutOfOrder);
    }

    [Fact]
    public async Task Ingress_FutureDeviceTime_DoesNotExtendKnown()
    {
        // SR-OCC-04: staleness uses the backend receipt time only; a future deviceTime is stored but never extends "known".
        await using var host = await OccupancyTestHost.CreateAsync();
        var now = host.Time.GetUtcNow();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant, eventAt: now, deviceTime: now.AddHours(1), clockSkew: true), Ct);

        host.Time.Advance(TimeSpan.FromSeconds(31));

        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), State(host.Queries.GetCurrent("orion")));
    }

    [Fact]
    public async Task Quality_incident_writes_a_rejected_row_only()
    {
        // US-008-AC5 lower seq (OT-07): Rejected row, OutOfOrder = 1, no state change, no event.
        await using var host = await OccupancyTestHost.CreateAsync();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Vacant), Ct);

        await host.Ingestion.RecordQualityIncidentAsync(new QualityIncident("sim-orion-01", "orion", OccupancyTestHost.Boot, host.Time.GetUtcNow(), "out_of_order"), Ct);
        await host.Ingestion.RecordQualityIncidentAsync(new QualityIncident("sim-orion-01", "orion", OccupancyTestHost.Boot, host.Time.GetUtcNow(), "stale_boot"), Ct);
        await host.Ingestion.RecordQualityIncidentAsync(new QualityIncident("sim-orion-01", "orion", OccupancyTestHost.Boot, host.Time.GetUtcNow(), "schema"), Ct);

        Assert.Equal(OccupancyState.Vacant, host.Queries.GetCurrent("orion").State);
        Assert.Single(host.Events.All);
        var rows = await host.RowsAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows.Skip(1), r =>
        {
            Assert.Equal(OccupancyEventKind.Rejected, r.Kind);
            Assert.True(r.OutOfOrder);
            Assert.False(r.Applied);
            Assert.Null(r.State);
        });
        Assert.Equal(["out_of_order", "stale_boot"], rows.Skip(1).Select(r => r.RejectReason));
    }

    [Fact]
    public async Task Offline_notice_sets_Unknown_DeviceOffline_at_once_and_next_observation_recovers()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        var first = host.Time.GetUtcNow();
        await host.Ingestion.RecordObservationAsync(host.Observation("polaris", OccupancyState.Vacant), Ct);
        host.Time.Advance(TimeSpan.FromSeconds(3));

        await host.Ingestion.RecordDeviceOfflineAsync(new DeviceOfflineNotice("sim-polaris-01", "polaris", OccupancyTestHost.Boot, host.Time.GetUtcNow()), Ct);

        var offline = host.Queries.GetCurrent("polaris");
        Assert.Equal((OccupancyState.Unknown, UnknownReason.DeviceOffline), State(offline));
        Assert.Equal(first, offline.ReceivedAtUtc); // "last updated" kept
        host.Time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Equal((OccupancyState.Unknown, UnknownReason.DeviceOffline), State(host.Queries.GetCurrent("polaris")));

        await host.Ingestion.RecordObservationAsync(host.Observation("polaris", OccupancyState.Occupied), Ct);

        Assert.Equal(OccupancyState.Occupied, host.Queries.GetCurrent("polaris").State);
        Assert.Equal(
            [(OccupancyState.Vacant, null, true), (OccupancyState.Unknown, UnknownReason.DeviceOffline, true), (OccupancyState.Occupied, null, true)],
            host.Events.For("polaris").Select(e => (e.Occupancy.State, e.Occupancy.UnknownReason, e.StateChanged)));
        Assert.Equal([OccupancyEventKind.Observation, OccupancyEventKind.Offline, OccupancyEventKind.Observation], (await host.RowsAsync()).Select(r => r.Kind));
    }

    [Fact]
    public async Task Message_from_a_device_that_is_not_the_rooms_sensor_is_ignored_with_a_warning()
    {
        await using var host = await OccupancyTestHost.CreateAsync();

        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied) with { DeviceId = "sim-vega-01" }, Ct);

        Assert.Equal(OccupancyState.Unknown, host.Queries.GetCurrent("orion").State);
        Assert.Empty(await host.RowsAsync());
        Assert.Empty(host.Events.All);
        Assert.Contains("Warning: Occupancy observation ignored: device is not the room's configured sensor: deviceId=sim-vega-01", host.Logs.Entries);
    }

    [Fact]
    public async Task Evidence_rows_carry_flags_and_backend_receipt_time_and_no_personal_data()
    {
        // SR-OCC-02
        await using var host = await OccupancyTestHost.CreateAsync();
        var received = host.Time.GetUtcNow();
        var eventAt = received.AddSeconds(-2);
        var deviceTime = received.AddSeconds(-2);
        var boot = Guid.NewGuid();

        await host.Ingestion.RecordObservationAsync(new OccupancyObservation("sim-nova-01", "nova", boot, OccupancyState.Occupied, eventAt, deviceTime, received, ClockSkew: true, Late: false), Ct);

        var row = Assert.Single(await host.RowsAsync());
        Assert.Equal("nova", row.RoomId);
        Assert.Equal("sim-nova-01", row.DeviceId);
        Assert.Equal(boot, row.BootId);
        Assert.Equal(OccupancyEventKind.Observation, row.Kind);
        Assert.Equal(OccupancyState.Occupied, row.State);
        Assert.Equal("SIMULATED", row.EvidenceClass);
        Assert.Equal(eventAt, row.EventAtUtc);
        Assert.Equal(deviceTime, row.DeviceTimeUtc);
        Assert.Equal(received, row.ReceivedAtUtc);
        Assert.True(row.Applied);
        Assert.True(row.ClockSkew);

        await using var connection = new SqliteConnection($"Data Source={host.DatabasePath}");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM pragma_table_info('occupancy_events') ORDER BY cid";
        var columns = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                columns.Add(reader.GetString(0));
            }
        }

        Assert.Equal(
            ["Id", "RoomId", "DeviceId", "BootId", "Kind", "State", "EvidenceClass", "EventAtUtc", "DeviceTimeUtc", "ReceivedAtUtc", "Applied", "ClockSkew", "Late", "OutOfOrder", "RejectReason"],
            columns);
    }

    [Fact]
    public async Task Occupancy_AfterRestart_UnknownUntilFreshTelemetry_and_records_survive()
    {
        var path = Path.Combine(Path.GetTempPath(), $"spacepulse-occupancy-{Guid.NewGuid():N}.db");
        try
        {
            await using (var first = await OccupancyTestHost.CreateAsync(path, keepDatabase: true))
            {
                await first.Ingestion.RecordObservationAsync(first.Observation("orion", OccupancyState.Occupied), Ct);
            }

            await using var second = await OccupancyTestHost.CreateAsync(path, OccupancyTestHost.Start.AddSeconds(5), keepDatabase: true);
            Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), State(second.Queries.GetCurrent("orion")));
            Assert.Null(second.Queries.GetCurrent("orion").ReceivedAtUtc);
            Assert.Single(await second.RowsAsync());
        }
        finally
        {
            OccupancyTestHost.DeleteDatabase(path);
        }
    }

    [Fact]
    public async Task Listening_report_is_exposed_through_IIngestionStatus()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        Assert.Null(host.Status.ListeningSinceUtc);

        var since = host.Time.GetUtcNow();
        host.Ingestion.ReportListening(since);
        Assert.Equal(since, host.Status.ListeningSinceUtc);

        host.Ingestion.ReportListening(null);
        Assert.Null(host.Status.ListeningSinceUtc);
    }

    [Fact]
    public async Task Reconfiguring_sensors_keeps_state_of_unchanged_rooms_and_ignores_a_second_device()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        await host.Ingestion.RecordObservationAsync(host.Observation("orion", OccupancyState.Occupied), Ct);

        host.Ingestion.ConfigureSensors([.. OccupancyTestHost.SeedSensors, new RoomSensor("orion", "sim-orion-02", "SIMULATED")]);

        Assert.Equal(OccupancyState.Occupied, host.Queries.GetCurrent("orion").State);
        Assert.Contains("Warning: Occupancy: second active device for a room ignored: deviceId=sim-orion-02", host.Logs.Entries);

        host.Ingestion.ConfigureSensors(OccupancyTestHost.SeedSensors.Where(s => s.RoomId != "orion").ToList());
        Assert.Equal((OccupancyState.Unknown, UnknownReason.NoSensor), State(host.Queries.GetCurrent("orion")));
    }

    [Fact]
    public async Task Concurrent_messages_of_one_room_are_serialised_one_row_and_one_event_each()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        var start = host.Time.GetUtcNow();

        await Task.WhenAll(Enumerable.Range(0, 40).Select(i =>
            host.Ingestion.RecordObservationAsync(host.Observation("lyra", i % 2 == 0 ? OccupancyState.Occupied : OccupancyState.Vacant, eventAt: start.AddMilliseconds(i), receivedAt: start), Ct)));

        var rows = await host.RowsAsync();
        Assert.Equal(40, rows.Count);
        Assert.Equal(rows.Count(r => r.Applied), host.Events.For("lyra").Count);
        var lastApplied = rows.Where(r => r.Applied).MaxBy(r => r.Id)!;
        Assert.Equal(lastApplied.State, host.Queries.GetCurrent("lyra").State);
        Assert.Equal(start.AddMilliseconds(39), rows.Where(r => r.Applied).Max(r => r.EventAtUtc));
    }

    [Fact]
    public async Task Occupancy_connections_use_a_native_busy_timeout_of_five_seconds()
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OccupancyDbContext>();

        await db.Database.OpenConnectionAsync(Ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "PRAGMA busy_timeout;";
        var timeout = Convert.ToInt32(await command.ExecuteScalarAsync(Ct), System.Globalization.CultureInfo.InvariantCulture);
        await db.Database.CloseConnectionAsync();

        Assert.Equal(SqliteBusyTimeoutInterceptor.BusyTimeoutMilliseconds, timeout);
    }

    private static (OccupancyState, UnknownReason?) State(RoomOccupancyDto dto) => (dto.State, dto.UnknownReason);
}
