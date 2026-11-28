using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json.Nodes;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>
/// DeviceIntegration → Occupancy (design §2.1 row decisions, mqtt:telemetry@v1 §4 steps 0/7/8): which messages reach
/// <see cref="IOccupancyIngestion"/>, with which flags. OT-06 (US-008-AC4), OT-10 (SR-OCC-01), SR-OCC-02/04/05.
/// </summary>
public sealed class OccupancyIngressTests
{
    private const string Orion = "sim-orion-01";
    private const string OccupancySound = "mqtt-telemetry-v1-valid-sim-occupancy-sound.json";
    private const string OnlineConnect = "mqtt-status-v1-valid-sim-online-connect.json";
    private const string OfflineLwt = "mqtt-status-v1-valid-sim-offline-lwt.json";
    private static readonly Guid FixtureBoot = Guid.Parse("0d6e3c8a-5b7f-4e2a-8c41-2f9d1a7b6e30");

    [Theory]
    [InlineData("occupied", OccupancyState.Occupied)]
    [InlineData("vacant", OccupancyState.Vacant)]
    [InlineData("unknown", OccupancyState.Unknown)]
    public async Task Accepted_occupancy_telemetry_is_forwarded_with_backend_receipt_time(string wire, OccupancyState expected)
    {
        var harness = new IngestionHarness();
        var deviceTime = harness.Time.GetUtcNow().AddSeconds(-2);

        var result = await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry(wire, 1, deviceTime));

        Assert.True(result.Accepted, result.RejectReason);
        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.Equal(Orion, observation.DeviceId);
        Assert.Equal("orion", observation.RoomId);
        Assert.Equal(FixtureBoot, observation.BootId);
        Assert.Equal(expected, observation.State);
        Assert.Equal(deviceTime, observation.EventAtUtc);
        Assert.Equal(deviceTime, observation.DeviceTimeUtc);
        Assert.Equal(harness.Time.GetUtcNow(), observation.ReceivedAtUtc);
        Assert.False(observation.ClockSkew);
        Assert.False(observation.Late);
    }

    [Fact]
    public async Task Ingress_UnsyncedClock_FlagsClockSkew()
    {
        var harness = new IngestionHarness();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, harness.Time.GetUtcNow(), timeSynced: false));

        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.True(observation.ClockSkew);
        Assert.Equal(harness.Time.GetUtcNow(), observation.EventAtUtc); // step 7: eventTime = receivedAt
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(-6, true)]
    public async Task Ingress_DeviceTimeOffBy6s_FlagsClockSkew(int offsetSeconds, bool skewed)
    {
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, now.AddSeconds(offsetSeconds)));

        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.Equal(skewed, observation.ClockSkew);
        Assert.Equal(skewed ? now : now.AddSeconds(offsetSeconds), observation.EventAtUtc);
        Assert.Equal(now.AddSeconds(offsetSeconds), observation.DeviceTimeUtc);
    }

    [Fact]
    public async Task Ingress_FutureDeviceTime_DoesNotExtendKnown()
    {
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 1, now.AddMinutes(10)));

        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.True(observation.ClockSkew);
        Assert.Equal(now, observation.EventAtUtc);
        Assert.Equal(now, observation.ReceivedAtUtc);
    }

    [Theory]
    [InlineData(30, false)]
    [InlineData(31, true)]
    public async Task Late_is_measured_on_the_raw_device_time_against_the_stale_threshold(int ageSeconds, bool late)
    {
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 1, now.AddSeconds(-ageSeconds)));

        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.Equal(late, observation.Late);
        Assert.True(observation.ClockSkew); // older than 5 s ⇒ eventTime replaced by receivedAt (a late message is also skewed)
        Assert.Equal(now, observation.EventAtUtc);
    }

    [Fact]
    public async Task Late_requires_a_synced_clock_unsynced_old_message_is_ClockSkew_only()
    {
        // ARCH-DEC-ITER02-30: Late = timeSynced ∧ receivedAt − deviceTime > staleThreshold.
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 1, now.AddMinutes(-5), timeSynced: false));

        var observation = Assert.Single(harness.Occupancy.Observations);
        Assert.False(observation.Late);
        Assert.True(observation.ClockSkew);
        Assert.Equal(now, observation.EventAtUtc);
    }

    [Fact]
    public async Task Telemetry_without_occupancy_creates_no_observation()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), "mqtt-telemetry-v1-valid-sim-item.json");

        Assert.True(result.Accepted, result.RejectReason);
        Assert.Equal(0, harness.Occupancy.TotalCalls);
    }

    [Theory]
    [InlineData("mqtt-telemetry-v1-invalid-i09-room-mismatch.json", Orion, RejectReasons.RoomMismatch)]
    [InlineData("mqtt-telemetry-v1-invalid-i02-raw-audio-field.json", Orion, RejectReasons.Schema)]
    [InlineData("mqtt-telemetry-v1-invalid-i03-occupancy-state-free.json", Orion, RejectReasons.Schema)]
    [InlineData("mqtt-telemetry-v1-invalid-i06-truncated.txt", Orion, RejectReasons.Malformed)]
    public async Task Telemetry_WrongRoom_SchemaInvalid_StateUnchanged(string fixture, string topicDevice, string reason)
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(topicDevice), fixture);

        Assert.Equal(reason, result.RejectReason);
        Assert.Equal(0, harness.Occupancy.TotalCalls);
        var entry = Assert.Single(harness.Logs.Entries);
        Assert.Equal($"MQTT message rejected: reason={reason} deviceId={topicDevice}", entry);
        Assert.Equal(DeviceConnection.Unknown, (await harness.DeviceAsync(Orion)).Connection);
    }

    [Fact]
    public async Task Telemetry_Unregistered_and_SourceMismatch_StateUnchanged()
    {
        var harness = new IngestionHarness(new RegisteredDevice { DeviceId = "pse84-orion-01", RoomId = "orion", EvidenceClass = EvidenceClasses.Simulated });
        var unregistered = Fixtures.Mutate(OccupancySound, o =>
        {
            o["deviceId"] = "sim-zeta-01";
            o["roomId"] = "zeta";
            o["occupancy"]!["state"] = "occupied";
        });

        Assert.Equal(RejectReasons.UnknownDevice, (await harness.PublishAsync(Fixtures.TelemetryTopic("sim-zeta-01"), unregistered)).RejectReason);
        Assert.Equal(
            RejectReasons.SourceMismatch,
            (await harness.PublishFixtureAsync(Fixtures.TelemetryTopic("pse84-orion-01"), "mqtt-telemetry-v1-invalid-i12-source-registry-mismatch.json")).RejectReason);

        Assert.Equal(0, harness.Occupancy.TotalCalls);
        Assert.Equal(
            ["MQTT message rejected: reason=unknown_device deviceId=sim-zeta-01", "MQTT message rejected: reason=source_mismatch deviceId=pse84-orion-01"],
            harness.Logs.Entries);
    }

    [Fact]
    public async Task Ingress_Reject_LogContainsNoPayloadMarker()
    {
        var harness = new IngestionHarness();
        const string Marker = "MARKER-7f3a";
        var roomMismatch = Fixtures.Mutate("mqtt-telemetry-v1-invalid-i09-room-mismatch.json", o => o["softwareVersion"] = Marker);
        var schemaInvalid = Fixtures.Mutate("mqtt-telemetry-v1-invalid-i02-raw-audio-field.json", o => o["softwareVersion"] = Marker);
        var retained = Fixtures.Mutate(OccupancySound, o => o["softwareVersion"] = Marker);

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), roomMismatch);
        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), schemaInvalid);
        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), retained, retained: true);

        Assert.Equal(3, harness.Logs.Entries.Count);
        Assert.All(harness.Logs.Entries, e => Assert.DoesNotContain(Marker, e, StringComparison.Ordinal));
        Assert.Equal(0, harness.Occupancy.TotalCalls);
    }

    [Fact]
    public async Task Telemetry_Retained_RejectedStateUnchanged()
    {
        var harness = new IngestionHarness();
        using var counter = new RejectCounter(RejectReasons.Retained);

        var result = await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, harness.Time.GetUtcNow()), retained: true);

        Assert.False(result.Accepted);
        Assert.Equal(RejectReasons.Retained, result.RejectReason);
        Assert.Equal(0, harness.Occupancy.TotalCalls); // no IOccupancyIngestion call ⇒ no occupancy_events row, no state change
        Assert.Equal(["MQTT message rejected: reason=retained deviceId=sim-orion-01"], harness.Logs.Entries);
        Assert.True(counter.Count >= 1);
        var device = await harness.DeviceAsync(Orion);
        Assert.Equal(DeviceConnection.Unknown, device.Connection); // not even "seen"
    }

    [Fact]
    public async Task Retained_telemetry_is_rejected_before_any_payload_check()
    {
        var harness = new IngestionHarness();

        var result = await harness.PublishFixtureAsync(Fixtures.TelemetryTopic(Orion), "mqtt-telemetry-v1-invalid-i06-truncated.txt", retained: true);

        Assert.Equal(RejectReasons.Retained, result.RejectReason);
    }

    [Fact]
    public async Task Retained_status_is_still_accepted_but_never_creates_evidence()
    {
        var harness = new IngestionHarness();

        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect, retained: true)).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        var retainedOffline = Fixtures.Mutate(OfflineLwt, o => o["messageId"] = Guid.NewGuid().ToString());
        Assert.True((await harness.PublishAsync(Fixtures.StatusTopic(Orion), retainedOffline, retained: true)).Accepted);

        Assert.Equal(DeviceConnection.Offline, (await harness.DeviceAsync(Orion)).Connection);
        Assert.Equal(0, harness.Occupancy.TotalCalls);
    }

    [Fact]
    public async Task Live_offline_status_is_forwarded_as_offline_notice()
    {
        var harness = new IngestionHarness();
        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OnlineConnect)).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(3));

        Assert.True((await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), OfflineLwt)).Accepted);

        var notice = Assert.Single(harness.Occupancy.Offline);
        Assert.Equal(new DeviceOfflineNotice(Orion, "orion", FixtureBoot, harness.Time.GetUtcNow()), notice);
        Assert.Empty(harness.Occupancy.Observations);
    }

    [Fact]
    public async Task Ingress_OutOfOrder_RecordsRejectEvent()
    {
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();
        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 42, now))).Accepted);

        var result = await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 41, now));

        Assert.Equal(RejectReasons.OutOfOrder, result.RejectReason);
        var incident = Assert.Single(harness.Occupancy.Incidents);
        Assert.Equal(new QualityIncident(Orion, "orion", FixtureBoot, now, "out_of_order"), incident);
        Assert.Single(harness.Occupancy.Observations); // only the first message
    }

    [Fact]
    public async Task Stale_boot_records_reject_event_with_the_old_boot()
    {
        var harness = new IngestionHarness();
        var bootB = Guid.NewGuid();
        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, harness.Time.GetUtcNow()))).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(5));
        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, harness.Time.GetUtcNow(), bootId: bootB))).Accepted);
        harness.Time.Advance(TimeSpan.FromSeconds(5));

        var result = await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 2, harness.Time.GetUtcNow()));

        Assert.Equal(RejectReasons.StaleBoot, result.RejectReason);
        var incident = Assert.Single(harness.Occupancy.Incidents);
        Assert.Equal("stale_boot", incident.RejectReason);
        Assert.Equal(FixtureBoot, incident.BootId);
        Assert.Equal([FixtureBoot, bootB], harness.Occupancy.Observations.Select(o => o.BootId));
    }

    [Fact]
    public async Task Duplicate_creates_no_evidence()
    {
        var harness = new IngestionHarness();
        var payload = Telemetry("vacant", 1, harness.Time.GetUtcNow());
        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), payload);

        Assert.Equal(RejectReasons.Duplicate, (await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), payload)).RejectReason);

        Assert.Single(harness.Occupancy.Observations);
        Assert.Single(harness.Occupancy.Noise); // the fixture carries sound: one noise + one observation, nothing for the duplicate
        Assert.Equal(2, harness.Occupancy.TotalCalls);
    }

    [Fact]
    public async Task Higher_seq_with_older_device_time_is_forwarded_for_occupancy_to_order()
    {
        // OT-07 (DeviceIntegration side): the pipeline orders by seq; Occupancy orders by eventTime (US-008-AC5).
        var harness = new IngestionHarness();
        var now = harness.Time.GetUtcNow();
        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("occupied", 10, now))).Accepted);

        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 11, now.AddSeconds(-3)))).Accepted);

        Assert.Equal([now, now.AddSeconds(-3)], harness.Occupancy.Observations.Select(o => o.EventAtUtc));
    }

    [Fact]
    public async Task Sound_of_accepted_telemetry_is_forwarded_before_occupancy_with_level_calibrated_and_receipt_time()
    {
        // US-034-AC1/AC3, ARCH-DEC-ITER03-7.
        var harness = new IngestionHarness();
        var payload = Fixtures.Mutate(OccupancySound, o =>
        {
            o["deviceTime"] = harness.Time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            o["sound"] = new JsonObject { ["levelDbA"] = 61.5, ["windowSec"] = 10, ["calibrated"] = true };
        });

        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), payload)).Accepted);

        Assert.Equal(new NoiseObservation(Orion, "orion", 61.5, true, harness.Time.GetUtcNow()), Assert.Single(harness.Occupancy.Noise));
        Assert.Equal(["noise", "observation"], harness.Occupancy.CallOrder);
    }

    [Fact]
    public async Task Sound_of_Late_telemetry_is_not_forwarded()
    {
        var harness = new IngestionHarness();

        await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), Telemetry("vacant", 1, harness.Time.GetUtcNow().AddSeconds(-31)));

        Assert.True(Assert.Single(harness.Occupancy.Observations).Late);
        Assert.Empty(harness.Occupancy.Noise);
    }

    [Fact]
    public async Task Sound_only_telemetry_forwards_noise_without_observation()
    {
        var harness = new IngestionHarness();
        var payload = Fixtures.Mutate(OccupancySound, o =>
        {
            o["deviceTime"] = harness.Time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            o.Remove("occupancy");
        });

        Assert.True((await harness.PublishAsync(Fixtures.TelemetryTopic(Orion), payload)).Accepted);

        var noise = Assert.Single(harness.Occupancy.Noise);
        Assert.False(noise.Calibrated);
        Assert.Empty(harness.Occupancy.Observations);
    }

    /// <summary>Valid simulated telemetry for <c>sim-orion-01</c> with the given occupancy state.</summary>
    internal static byte[] Telemetry(string state, long seq, DateTimeOffset deviceTime, bool timeSynced = true, Guid? bootId = null) =>
        Fixtures.Mutate(OccupancySound, o =>
        {
            o["messageId"] = Guid.NewGuid().ToString();
            o["seq"] = seq;
            o["deviceTime"] = deviceTime.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            o["timeSynced"] = timeSynced;
            o["occupancy"] = new JsonObject { ["state"] = state, ["confidence"] = 0.9 };
            if (bootId is { } boot)
            {
                o["bootId"] = boot.ToString();
            }
        });

    /// <summary>Counts <c>mqtt_rejected_total</c> increments with one reason (other tests may run in parallel ⇒ ≥ checks).</summary>
    private sealed class RejectCounter : IDisposable
    {
        private readonly MeterListener listener = new();
        private long count;

        public RejectCounter(string reason)
        {
            listener.InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == "SpacePulse.DeviceIntegration" && instrument.Name == "mqtt_rejected_total")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            };
            listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            {
                foreach (var tag in tags)
                {
                    if (tag.Key == "reason" && Equals(tag.Value, reason))
                    {
                        Interlocked.Add(ref count, value);
                    }
                }
            });
            listener.Start();
        }

        public long Count => Interlocked.Read(ref count);

        public void Dispose() => listener.Dispose();
    }
}
