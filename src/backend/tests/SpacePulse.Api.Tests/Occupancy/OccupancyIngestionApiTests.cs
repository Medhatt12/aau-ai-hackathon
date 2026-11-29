using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.Api.Tests.Infrastructure;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;

namespace SpacePulse.Api.Tests.Occupancy;

/// <summary>
/// Full host, device traffic injected through <see cref="IDeviceMessageSink"/> (design §1.4/§9): US-008-AC1…AC6 end to end
/// through DeviceIntegration → Occupancy (OT-04, OT-05, OT-06, OT-07, OT-08, OT-10 API parts). R4 arrives with T02c, so the
/// state is read through <see cref="IOccupancyQueries"/>.
/// CR-I4-10: runs in a non-parallel collection so the &lt; 1 s wall-clock assertions are not competing with the other
/// test classes of this assembly for CPU.
/// </summary>
[Collection(OccupancyLatencyTests.Name)]
public sealed class OccupancyIngestionApiTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 8, 50, 0, TimeSpan.Zero);
    private static readonly Guid Boot = Guid.Parse("0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Startup_sensor_rooms_are_Unknown_Stale_and_Atlas_is_Unknown_NoSensor()
    {
        // OT-08 (US-008-AC6) + sensor push at startup (design §1) + SR-OCC-03 (Unknown until fresh telemetry).
        using var host = new Host();

        Assert.Equal(new RoomOccupancyDto("atlas", OccupancyState.Unknown, UnknownReason.NoSensor, null, null, null), host.Queries.GetCurrent("atlas"));
        foreach (var room in new[] { "cygnus", "lyra", "nova", "orion", "polaris", "vega" })
        {
            Assert.Equal(new RoomOccupancyDto(room, OccupancyState.Unknown, UnknownReason.Stale, "SIMULATED", null, null), host.Queries.GetCurrent(room));
        }
    }

    [Fact]
    public async Task Atlas_stays_Unknown_NoSensor_whatever_traffic_arrives()
    {
        using var host = new Host();

        var result = await host.InjectAsync(Telemetry("sim-atlas-01", "atlas", 1, host.Now, "vacant"));
        host.Time.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal(RejectReasons.UnknownDevice, result.RejectReason);
        Assert.Equal(new RoomOccupancyDto("atlas", OccupancyState.Unknown, UnknownReason.NoSensor, null, null, null), host.Queries.GetCurrent("atlas"));
        Assert.Empty(await host.RowsAsync());
    }

    [Fact]
    public async Task Occupied_message_sets_Occupied_within_one_second()
    {
        // US-008-AC1 (OT-04). CR-I4-10: the < 1 s bound is the latency of a *warm* Occupied message. A priming telemetry for
        // another device/room (vega) is ingested and awaited first, so the one-off cold-start cost of the first ingestion
        // after host start (JIT, EF model/SQLite connection warm-up, first event dispatch) is not measured.
        using var host = new Host();
        var priming = await host.InjectAsync(Telemetry("sim-vega-01", "vega", 1, host.Now.AddSeconds(-1), "vacant"));
        Assert.True(priming.Accepted, priming.RejectReason);
        Assert.Equal(OccupancyState.Vacant, host.Queries.GetCurrent("vega").State);
        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), (host.Queries.GetCurrent("orion").State, host.Queries.GetCurrent("orion").UnknownReason));
        var stopwatch = Stopwatch.StartNew();

        var result = await host.InjectAsync(Telemetry("sim-orion-01", "orion", 1, host.Now.AddSeconds(-1), "occupied"));
        var current = host.Queries.GetCurrent("orion");
        stopwatch.Stop();

        Assert.True(result.Accepted, result.RejectReason);
        Assert.Equal(new RoomOccupancyDto("orion", OccupancyState.Occupied, null, "SIMULATED", host.Now.AddSeconds(-1), host.Now), current);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.Elapsed}");
        var rows = await host.RowsAsync();
        Assert.Equal(2, rows.Count); // [0] = vega priming, [1] = orion
        var row = rows[1];
        Assert.Equal(("Observation", "Occupied", true, false, false, false), (row.Kind, row.State, row.Applied, row.ClockSkew, row.Late, row.OutOfOrder));
        Assert.Equal(host.Now.ToUnixTimeMilliseconds(), row.ReceivedAtUtc);
    }

    [Fact]
    public async Task Last_valid_message_31s_old_is_Unknown_never_Vacant_and_a_fresh_Vacant_recovers()
    {
        // US-008-AC2 (OT-05) and US-008-AC3 (OT-04)
        using var host = new Host();
        await host.InjectAsync(Telemetry("sim-vega-01", "vega", 1, host.Now, "vacant"));

        host.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(OccupancyState.Vacant, host.Queries.GetCurrent("vega").State);
        host.Time.Advance(TimeSpan.FromSeconds(1));
        var stale = host.Queries.GetCurrent("vega");
        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), (stale.State, stale.UnknownReason));

        var stopwatch = Stopwatch.StartNew();
        await host.InjectAsync(Telemetry("sim-vega-01", "vega", 2, host.Now, "vacant"));
        var recovered = host.Queries.GetCurrent("vega");
        stopwatch.Stop();

        Assert.Equal((OccupancyState.Vacant, (UnknownReason?)null), (recovered.State, recovered.UnknownReason));
        Assert.Equal(host.Now, recovered.ReceivedAtUtc);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(1), $"took {stopwatch.Elapsed}");
    }

    [Fact]
    public async Task Device_sent_unknown_then_Vacant()
    {
        // US-008-AC3: Unknown + valid Vacant ⇒ Vacant
        using var host = new Host();
        await host.InjectAsync(Telemetry("sim-lyra-01", "lyra", 1, host.Now, "unknown"));
        var unknown = host.Queries.GetCurrent("lyra");
        Assert.Equal((OccupancyState.Unknown, UnknownReason.SensorUnknown), (unknown.State, unknown.UnknownReason));
        host.Time.Advance(TimeSpan.FromSeconds(5));

        await host.InjectAsync(Telemetry("sim-lyra-01", "lyra", 2, host.Now, "vacant"));

        Assert.Equal(OccupancyState.Vacant, host.Queries.GetCurrent("lyra").State);
    }

    [Fact]
    public async Task Schema_invalid_unregistered_and_wrong_room_are_discarded_state_unchanged()
    {
        // US-008-AC4 (OT-06): discarded, logged without personal data, state unchanged, no evidence row.
        using var host = new Host();
        await host.InjectAsync(Telemetry("sim-orion-01", "orion", 1, host.Now, "vacant"));
        var before = host.Queries.GetCurrent("orion");
        var schemaInvalid = Telemetry("sim-orion-01", "orion", 2, host.Now, "occupied", o => o["occupancy"]!["state"] = "free");
        var unregistered = Telemetry("sim-zeta-01", "orion", 3, host.Now, "occupied");
        var wrongRoom = Telemetry("sim-orion-01", "lyra", 4, host.Now, "occupied");

        Assert.Equal(RejectReasons.Schema, (await host.InjectAsync(schemaInvalid)).RejectReason);
        Assert.Equal(RejectReasons.UnknownDevice, (await host.InjectAsync(unregistered)).RejectReason);
        Assert.Equal(RejectReasons.RoomMismatch, (await host.InjectAsync(wrongRoom)).RejectReason);

        Assert.Equal(before, host.Queries.GetCurrent("orion"));
        Assert.Equal(OccupancyState.Unknown, host.Queries.GetCurrent("lyra").State);
        Assert.Single(await host.RowsAsync());
        var rejections = host.Factory.Logs.Entries.Where(e => e.Contains("MQTT message rejected", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, rejections.Count);
        Assert.All(rejections, e => Assert.DoesNotContain("sim-0.1.0", e, StringComparison.Ordinal)); // no payload fragments
    }

    [Fact]
    public async Task Telemetry_Retained_RejectedStateUnchanged()
    {
        // OT-10 / SR-OCC-01 (F-14)
        using var host = new Host();

        var result = await host.InjectAsync(Telemetry("sim-orion-01", "orion", 1, host.Now, "vacant"), retained: true);

        Assert.Equal(RejectReasons.Retained, result.RejectReason);
        Assert.Equal((OccupancyState.Unknown, UnknownReason.Stale), (host.Queries.GetCurrent("orion").State, host.Queries.GetCurrent("orion").UnknownReason));
        Assert.Empty(await host.RowsAsync());
        Assert.Contains(host.Factory.Logs.Entries, e => e.Contains("MQTT message rejected: reason=retained deviceId=sim-orion-01", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Older_timestamp_than_last_accepted_is_ignored_and_lower_seq_is_recorded_as_rejected()
    {
        // US-008-AC5 (OT-07)
        using var host = new Host();
        await host.InjectAsync(Telemetry("sim-orion-01", "orion", 10, host.Now, "occupied"));
        host.Time.Advance(TimeSpan.FromSeconds(2));

        var olderTime = await host.InjectAsync(Telemetry("sim-orion-01", "orion", 11, host.Now.AddSeconds(-4), "vacant"));
        var lowerSeq = await host.InjectAsync(Telemetry("sim-orion-01", "orion", 9, host.Now, "vacant"));

        Assert.True(olderTime.Accepted, olderTime.RejectReason);
        Assert.Equal(RejectReasons.OutOfOrder, lowerSeq.RejectReason);
        Assert.Equal(OccupancyState.Occupied, host.Queries.GetCurrent("orion").State);
        var rows = await host.RowsAsync();
        Assert.Equal(
            [("Observation", true, false, (string?)null), ("Observation", false, true, null), ("Rejected", false, true, "out_of_order")],
            rows.Select(r => (r.Kind, r.Applied, r.OutOfOrder, r.RejectReason)));
    }

    [Fact]
    public async Task Live_offline_status_makes_the_room_Unknown_DeviceOffline()
    {
        using var host = new Host();
        await host.InjectAsync(Telemetry("sim-polaris-01", "polaris", 1, host.Now, "vacant"));

        var offline = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["messageId"] = Guid.NewGuid().ToString(),
            ["deviceId"] = "sim-polaris-01",
            ["roomId"] = "polaris",
            ["source"] = "simulated",
            ["softwareVersion"] = "sim-0.1.0+presence@sim",
            ["bootId"] = Boot.ToString(),
            ["seq"] = 0,
            ["deviceTime"] = Iso(host.Now),
            ["timeSynced"] = true,
            ["state"] = "offline",
            ["reason"] = "lwt",
        }.ToJsonString());
        var result = await host.InjectAsync(new DeviceMessage("spacepulse/v1/aau/devices/sim-polaris-01/status", offline));

        Assert.True(result.Accepted, result.RejectReason);
        var current = host.Queries.GetCurrent("polaris");
        Assert.Equal((OccupancyState.Unknown, UnknownReason.DeviceOffline), (current.State, current.UnknownReason));
        Assert.Equal(["Observation", "Offline"], (await host.RowsAsync()).Select(r => r.Kind));
    }

    [Fact]
    public void Mqtt_disabled_means_listening_since_process_start()
    {
        // ARCH-DEC-ITER02-21a: SpacePulse:Mqtt:Enabled=false (tests) ⇒ listening since process start.
        using var host = new Host();

        Assert.Equal(Start, host.Factory.Services.GetRequiredService<IIngestionStatus>().ListeningSinceUtc);
    }

    private static DeviceMessage Telemetry(string deviceId, string roomId, long seq, DateTimeOffset deviceTime, string state, Action<JsonObject>? mutate = null)
    {
        var payload = new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["messageId"] = Guid.NewGuid().ToString(),
            ["deviceId"] = deviceId,
            ["roomId"] = roomId,
            ["source"] = "simulated",
            ["softwareVersion"] = "sim-0.1.0+presence@sim",
            ["bootId"] = Boot.ToString(),
            ["seq"] = seq,
            ["deviceTime"] = Iso(deviceTime),
            ["timeSynced"] = true,
            ["occupancy"] = new JsonObject { ["state"] = state, ["confidence"] = 0.9 },
        };
        mutate?.Invoke(payload);
        return new DeviceMessage($"spacepulse/v1/aau/devices/{deviceId}/telemetry", Encoding.UTF8.GetBytes(payload.ToJsonString()));
    }

    private static string Iso(DateTimeOffset instant) =>
        instant.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private sealed record EvidenceRow(string Kind, string? State, bool Applied, bool ClockSkew, bool Late, bool OutOfOrder, string? RejectReason, long ReceivedAtUtc);

    /// <summary>A started host on a controllable clock (fresh temp database per test).</summary>
    private sealed class Host : IDisposable
    {
        public Host()
        {
            // CR-I4-04: no EnergyEngine in this host — it would be a second SQLite writer reacting to every injected
            // occupancy event and could slow the < 1 s wall-clock assertions (as GhostBookingEvaluator is removed).
            Factory = new SpacePulseApiFactory { Time = Time, ConfigureServices = RemoveEnergyEngine };
            Sink = Factory.Services.GetRequiredService<IDeviceMessageSink>(); // starts the host (migrations, sensor push)
            Queries = Factory.Services.GetRequiredService<IOccupancyQueries>();
        }

        private static void RemoveEnergyEngine(IServiceCollection services)
        {
            var engine = services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType?.Name == "EnergyEngine").ToList();
            Assert.Single(engine); // guard: the registration this removal relies on still exists
            services.Remove(engine[0]);
        }

        public FakeTimeProvider Time { get; } = new(Start);

        public DateTimeOffset Now => Time.GetUtcNow();

        public SpacePulseApiFactory Factory { get; }

        public IDeviceMessageSink Sink { get; }

        public IOccupancyQueries Queries { get; }

        public Task<IngestionResult> InjectAsync(DeviceMessage message, bool retained = false) =>
            Sink.HandleAsync(retained ? message with { Retained = true } : message, Ct);

        public async Task<List<EvidenceRow>> RowsAsync()
        {
            await using var connection = new SqliteConnection(Factory.ConnectionString);
            await connection.OpenAsync(Ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT Kind, State, Applied, ClockSkew, Late, OutOfOrder, RejectReason, ReceivedAtUtc FROM occupancy_events ORDER BY Id";
            var rows = new List<EvidenceRow>();
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                rows.Add(new EvidenceRow(
                    reader.GetString(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.GetBoolean(2),
                    reader.GetBoolean(3),
                    reader.GetBoolean(4),
                    reader.GetBoolean(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.GetInt64(7)));
            }

            return rows;
        }

        public void Dispose() => Factory.Dispose();
    }
}

/// <summary>CR-I4-10: wall-clock latency tests run alone within this assembly (no parallel test classes).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OccupancyLatencyTests
{
    public const string Name = "Occupancy latency (non-parallel)";
}
