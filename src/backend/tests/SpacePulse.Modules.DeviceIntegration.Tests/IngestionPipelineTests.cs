using System.Text;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using Xunit;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>ITER-00 MQTT ingestion (mqtt:status@v1, mqtt:telemetry@v1 §4) and the D1 connection rule.</summary>
public sealed class IngestionPipelineTests
{
    private const string Orion = "sim-orion-01";
    private const string OnlineConnect = "mqtt-status-v1-valid-sim-online-connect.json";
    private const string OfflineLwt = "mqtt-status-v1-valid-sim-offline-lwt.json";
    private const string OccupancySound = "mqtt-telemetry-v1-valid-sim-occupancy-sound.json";

    [Fact]
    public async Task Device_is_unknown_until_a_valid_message_arrives()
    {
        var harness = new IngestionHarness();

        var device = await harness.DeviceAsync(Orion);

        Assert.Equal(DeviceConnection.Unknown, device.Connection);
        Assert.Null(device.LastSeenUtc);
        Assert.Null(device.SoftwareVersion);
        Assert.Equal(EvidenceClasses.Simulated, device.EvidenceClass);
    }

    [Fact]
    public async Task Valid_status_fixture_updates_last_seen_with_backend_receipt_time()
    {
        var harness = new IngestionHarness();
        harness.Time.Advance(TimeSpan.FromMinutes(5)); // device clock in the fixture is now 5 min behind

        var result = await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect);

        Assert.True(result.Accepted, result.RejectReason);
        var device = await harness.DeviceAsync(Orion);
        Assert.Equal(DeviceConnection.Online, device.Connection);
        Assert.Equal(harness.Time.GetUtcNow(), device.LastSeenUtc);
        Assert.Equal("sim-0.1.0+presence@sim", device.SoftwareVersion);
        Assert.Equal(EvidenceClasses.Simulated, device.EvidenceClass);
    }

    [Fact]
    public async Task Valid_telemetry_fixture_updates_last_seen()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), OccupancySound);

        Assert.True(result.Accepted, result.RejectReason);
        Assert.Equal(DeviceConnection.Online, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Offline_lwt_sets_device_offline_and_counts_as_seen()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect)).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(20));

        var result = await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OfflineLwt);

        Assert.True(result.Accepted, result.RejectReason);
        var device = await harness.DeviceAsync(Orion);
        Assert.Equal(DeviceConnection.Offline, device.Connection);
        Assert.Equal(harness.Time.GetUtcNow(), device.LastSeenUtc);
    }

    [Fact]
    public async Task Retained_lwt_after_backend_start_reports_offline()
    {
        var harness = new IngestionHarness();

        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OfflineLwt)).Accepted);

        Assert.Equal(DeviceConnection.Offline, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Device_becomes_offline_when_last_seen_is_older_than_stale_threshold()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect)).Accepted);

        harness.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(DeviceConnection.Online, (await harness.DeviceAsync(Orion)).Connection); // boundary: not "> 30 s" yet

        harness.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(DeviceConnection.Offline, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Heartbeat_after_lwt_from_new_boot_brings_device_back_online()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OfflineLwt)).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(10));

        var reconnect = Fixtures.Mutate(OnlineConnect, o =>
        {
            o["messageId"] = Guid.NewGuid().ToString();
            o["bootId"] = Guid.NewGuid().ToString();
        });
        var result = await harness.PublishAsync(Fixtures.StatusTopic(Orion), reconnect);

        Assert.True(result.Accepted, result.RejectReason);
        Assert.Equal(DeviceConnection.Online, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Unknown_device_is_rejected_and_not_listed()
    {
        var harness = new IngestionHarness();
        var payload = Fixtures.Mutate(OnlineConnect, o =>
        {
            o["deviceId"] = "sim-zeta-01";
            o["roomId"] = "zeta";
        });

        var result = await harness.PublishAsync(Fixtures.StatusTopic("sim-zeta-01"), payload);

        Assert.False(result.Accepted);
        Assert.Equal(RejectReasons.UnknownDevice, result.RejectReason);
        Assert.DoesNotContain(await harness.Queries.ListAsync(CancellationToken.None), d => d.DeviceId == "sim-zeta-01");
    }

    [Fact]
    public async Task Inactive_device_is_rejected()
    {
        var harness = new IngestionHarness();
        harness.Registry.Load(DeviceSeed.Create().Select(d => { d.Active = d.DeviceId != Orion; return d; }));

        var result = await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect);

        Assert.Equal(RejectReasons.UnknownDevice, result.RejectReason);
        Assert.DoesNotContain(await harness.Queries.ListAsync(CancellationToken.None), d => d.DeviceId == Orion);
    }

    [Fact]
    public async Task Topic_and_payload_device_mismatch_is_rejected_as_identity()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.StatusTopic("sim-lyra-01"), OnlineConnect);

        Assert.Equal(RejectReasons.Identity, result.RejectReason);
        Assert.Equal(DeviceConnection.Unknown, (await harness.DeviceAsync("sim-lyra-01")).Connection);
        Assert.Equal(DeviceConnection.Unknown, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Room_mismatch_with_registry_is_rejected()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), "mqtt-telemetry-v1-invalid-i09-room-mismatch.json");

        Assert.Equal(RejectReasons.RoomMismatch, result.RejectReason);
        Assert.Equal(DeviceConnection.Unknown, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Source_mismatch_with_registry_evidence_class_is_rejected()
    {
        // Fixture context: pse84-orion-01 registered as SIMULATED while the payload says "physical".
        var harness = new IngestionHarness(new RegisteredDevice { DeviceId = "pse84-orion-01", RoomId = "orion", EvidenceClass = EvidenceClasses.Simulated });

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic("pse84-orion-01"), "mqtt-telemetry-v1-invalid-i12-source-registry-mismatch.json");

        Assert.Equal(RejectReasons.SourceMismatch, result.RejectReason);
    }

    [Fact]
    public async Task Physical_device_registered_as_hw_physical_is_accepted()
    {
        var harness = new IngestionHarness(new RegisteredDevice { DeviceId = "pse84-orion-01", RoomId = "orion", EvidenceClass = EvidenceClasses.HwPhysical });

        Assert.True((await harness.PublishFixtureAsync(Fixtures.TelemetryTopic("pse84-orion-01"), "mqtt-telemetry-v1-valid-physical-presence.json")).Accepted);
    }

    [Fact]
    public async Task Truncated_payload_is_rejected_as_malformed()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), "mqtt-telemetry-v1-invalid-i06-truncated.txt");

        Assert.Equal(RejectReasons.Malformed, result.RejectReason);
    }

    [Theory]
    [InlineData("mqtt-telemetry-v1-invalid-i02-raw-audio-field.json")]
    [InlineData("mqtt-telemetry-v1-invalid-i05-devicetime-offset.json")]
    public async Task Schema_invalid_telemetry_is_rejected(string fixture)
    {
        var harness = new IngestionHarness();

        Assert.Equal(RejectReasons.Schema, (await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), fixture)).RejectReason);
    }

    [Fact]
    public async Task Status_payload_on_telemetry_topic_is_rejected_by_schema()
    {
        var harness = new IngestionHarness();

        Assert.Equal(RejectReasons.Schema, (await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), OnlineConnect)).RejectReason);
    }

    [Fact]
    public async Task Oversize_payload_is_rejected_before_parsing()
    {
        var harness = new IngestionHarness();
        var payload = Encoding.UTF8.GetBytes(new string(' ', 3000) + "{}");

        Assert.Equal(RejectReasons.Oversize, (await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), payload)).RejectReason);
    }

    [Theory]
    [InlineData("spacepulse/v1/aau/devices/sim-orion-01/cmd")]
    [InlineData("spacepulse/v1/other/devices/sim-orion-01/status")]
    [InlineData("spacepulse/v1/aau/devices/SIM-ORION-01/status")]
    [InlineData("spacepulse/v1/aau/devices/sim-orion-01/status/extra")]
    public async Task Unexpected_topic_is_rejected(string topic)
    {
        var harness = new IngestionHarness();

        Assert.Equal(RejectReasons.Topic, (await harness.PublishFixtureAsync(topic, OnlineConnect)).RejectReason);
    }

    [Fact]
    public async Task Duplicate_message_id_is_dropped()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), OccupancySound)).Accepted);

        Assert.Equal(RejectReasons.Duplicate, (await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), OccupancySound)).RejectReason);
    }

    [Fact]
    public async Task Lower_sequence_from_same_boot_is_rejected_as_out_of_order()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), OccupancySound)).Accepted); // seq 42
        var older = Fixtures.Mutate(OccupancySound, o =>
        {
            o["messageId"] = Guid.NewGuid().ToString();
            o["seq"] = 41;
        });

        Assert.Equal(RejectReasons.OutOfOrder, (await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), older)).RejectReason);
    }

    [Fact]
    public async Task Message_from_superseded_boot_is_rejected_as_stale_boot()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect)).Accepted); // boot A
        harness.Time.Advance(TimeSpan.FromSeconds(5));
        var bootB = Fixtures.Mutate(OnlineConnect, o =>
        {
            o["messageId"] = Guid.NewGuid().ToString();
            o["bootId"] = Guid.NewGuid().ToString();
        });
        Assert.True((await harness.PublishAsync(Fixtures.StatusTopic(Orion), bootB)).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(5));

        // Late LWT of boot A must not flip the device offline.
        var result = await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OfflineLwt);

        Assert.Equal(RejectReasons.StaleBoot, result.RejectReason);
        Assert.Equal(DeviceConnection.Online, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Rejections_log_reason_and_device_id_but_no_payload()
    {
        var harness = new IngestionHarness();

        await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), "mqtt-telemetry-v1-invalid-i09-room-mismatch.json");

        var entry = Assert.Single(harness.Logs.Entries);
        Assert.Contains("room_mismatch", entry, StringComparison.Ordinal);
        Assert.Contains(Orion, entry, StringComparison.Ordinal);
        Assert.DoesNotContain("lyra", entry, StringComparison.Ordinal);
        Assert.DoesNotContain("6f1c2a9e", entry, StringComparison.Ordinal);
    }

    [Fact]
    public void Subscriptions_never_use_multi_level_wildcard()
    {
        Assert.Equal(
            ["spacepulse/v1/aau/devices/+/status", "spacepulse/v1/aau/devices/+/telemetry", "spacepulse/v1/aau/devices/+/ack"],
            DeviceIngestionPipeline.SubscriptionTopics);
        Assert.DoesNotContain(DeviceIngestionPipeline.SubscriptionTopics, t => t.Contains('#', StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, 0, false, DeviceConnection.Unknown)]
    [InlineData(0, 0, false, DeviceConnection.Online)]
    [InlineData(0, 30, false, DeviceConnection.Online)]
    [InlineData(0, 31, false, DeviceConnection.Offline)]
    [InlineData(0, 1, true, DeviceConnection.Offline)]
    public void Connection_rule(int? lastSeenOffsetSeconds, int nowOffsetSeconds, bool lastStatusOffline, string expected)
    {
        var start = IngestionHarness.Start;
        var state = lastSeenOffsetSeconds is { } offset ? new DeviceRuntimeState(start.AddSeconds(offset), "v", lastStatusOffline) : null;

        Assert.Equal(expected, DeviceConnectionRule.Evaluate(state, start.AddSeconds(nowOffsetSeconds), TimeSpan.FromSeconds(30)));
    }
}
