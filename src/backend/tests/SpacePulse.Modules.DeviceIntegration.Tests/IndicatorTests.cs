using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MQTTnet.Server;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using Xunit;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>
/// DT-01 (feat-007-008 design §10): mqtt:ack@v1 ingress — schema, identity, registry, retained, messageId dedup, no seq
/// ordering, liveness; status.indicatorMode exposed via <see cref="IIndicatorDevices"/> (DT-02 part).
/// </summary>
public sealed class IndicatorAckIngressTests
{
    private const string Orion = "sim-orion-01";
    private static readonly Guid CommandId = Guid.Parse("5c0e8b1a-2f3d-4e5a-9b6c-7d8e9f0a1b2c");

    public static TheoryData<string, IndicatorAckResult, string?, bool> ValidSimFixtures() => new()
    {
        { "mqtt-ack-v1-valid-sim-completed.json", IndicatorAckResult.Completed, "eco", false },
        { "mqtt-ack-v1-valid-sim-duplicate-reack.json", IndicatorAckResult.Completed, "eco", true },
        { "mqtt-ack-v1-valid-sim-rejected-invalid-command.json", IndicatorAckResult.Rejected, "comfort", false },
    };

    [Theory]
    [MemberData(nameof(ValidSimFixtures))]
    public async Task Valid_ack_fixture_is_accepted_and_published_as_IndicatorAckReceived(string fixture, IndicatorAckResult result, string? mode, bool duplicate)
    {
        var harness = new IngestionHarness();

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), fixture);

        Assert.True(outcome.Accepted, outcome.RejectReason);
        var ack = Assert.IsType<IndicatorAckReceived>(Assert.Single(harness.Events.All));
        Assert.Equal((Orion, "orion", CommandId, result, mode, duplicate), (ack.DeviceId, ack.RoomId, ack.CommandId, ack.Result, ack.IndicatorMode, ack.Duplicate));
        Assert.Equal(harness.Time.GetUtcNow(), ack.ReceivedAtUtc);
        Assert.Equal(0, harness.Occupancy.TotalCalls); // an ack never changes occupancy
    }

    [Fact]
    public async Task Physical_expired_fixture_is_accepted_for_a_registered_physical_device()
    {
        var harness = new IngestionHarness(new RegisteredDevice { DeviceId = "pse84-orion-01", RoomId = "orion", EvidenceClass = EvidenceClasses.HwPhysical });

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic("pse84-orion-01"), "mqtt-ack-v1-valid-physical-expired.json");

        Assert.True(outcome.Accepted, outcome.RejectReason);
        var ack = Assert.IsType<IndicatorAckReceived>(Assert.Single(harness.Events.All));
        Assert.Equal((IndicatorAckResult.Expired, "expired", 3), (ack.Result, ack.Reason, ack.Attempt));
    }

    [Theory]
    [InlineData("mqtt-ack-v1-invalid-a01-failed-no-reason.json")]
    [InlineData("mqtt-ack-v1-invalid-a02-completed-no-indicatormode.json")]
    [InlineData("mqtt-ack-v1-invalid-a03-result-ok.json")]
    public async Task Schema_invalid_ack_is_rejected_without_event(string fixture)
    {
        var harness = new IngestionHarness();

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), fixture);

        Assert.Equal((false, RejectReasons.Schema), (outcome.Accepted, outcome.RejectReason));
        Assert.Empty(harness.Events.All);
    }

    [Fact]
    public async Task A05_identity_mismatch_is_rejected()
    {
        var harness = new IngestionHarness();

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-invalid-a05-identity-mismatch.json");

        Assert.Equal(RejectReasons.Identity, outcome.RejectReason);
        Assert.Empty(harness.Events.All);
    }

    [Fact]
    public async Task A04_unknown_command_passes_ingress_correlation_is_done_by_Energy()
    {
        var harness = new IngestionHarness();

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-invalid-a04-unknown-command.json");

        Assert.True(outcome.Accepted, outcome.RejectReason);
        Assert.Single(harness.Events.All);
    }

    [Fact]
    public async Task Retained_ack_is_rejected_as_retained()
    {
        var harness = new IngestionHarness();

        var outcome = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-valid-sim-completed.json", retained: true);

        Assert.Equal(RejectReasons.Retained, outcome.RejectReason);
        Assert.Empty(harness.Events.All);
    }

    [Fact]
    public async Task Unknown_device_and_wrong_room_are_rejected()
    {
        var harness = new IngestionHarness();
        var unknown = Fixtures.Mutate("mqtt-ack-v1-valid-sim-completed.json", n => n["deviceId"] = "sim-mars-01");
        var wrongRoom = Fixtures.Mutate("mqtt-ack-v1-valid-sim-completed.json", n => n["roomId"] = "lyra");

        Assert.Equal(RejectReasons.UnknownDevice, (await harness.PublishAsync(Fixtures.AckTopic("sim-mars-01"), unknown)).RejectReason);
        Assert.Equal(RejectReasons.RoomMismatch, (await harness.PublishAsync(Fixtures.AckTopic(Orion), wrongRoom)).RejectReason);
        Assert.Empty(harness.Events.All);
    }

    [Fact]
    public async Task Duplicate_messageId_is_dropped_and_seq_is_not_used_for_ordering()
    {
        var harness = new IngestionHarness();

        Assert.True((await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-valid-sim-duplicate-reack.json")).Accepted);
        Assert.Equal(RejectReasons.Duplicate, (await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-valid-sim-duplicate-reack.json")).RejectReason);

        // seq 501 < 502 already seen: acks are correlated by commandId, never dropped as out_of_order.
        var lower = await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-valid-sim-completed.json");

        Assert.True(lower.Accepted, lower.RejectReason);
        Assert.Equal(2, harness.Events.All.Count);
    }

    [Fact]
    public async Task Accepted_ack_updates_last_seen()
    {
        var harness = new IngestionHarness();
        harness.Time.Advance(TimeSpan.FromSeconds(7));

        await harness.PublishFixtureAsync(Fixtures.AckTopic(Orion), "mqtt-ack-v1-valid-sim-completed.json");

        var device = await harness.DeviceAsync(Orion);
        Assert.Equal(DeviceConnection.Online, device.Connection);
        Assert.Equal(harness.Time.GetUtcNow(), device.LastSeenUtc);
    }

    [Fact]
    public async Task Status_indicatorMode_is_exposed_with_receipt_time_and_kept_across_offline_status()
    {
        var harness = new IngestionHarness();
        Assert.Null(harness.Indicators.FindByRoom("orion")!.ReportedIndicatorMode);

        harness.Time.Advance(TimeSpan.FromSeconds(3));
        await harness.PublishFixtureAsync(Fixtures.StatusTopic(Orion), "mqtt-status-v1-valid-sim-online-connect.json");
        var reportedAt = harness.Time.GetUtcNow();
        var online = harness.Indicators.FindByRoom("orion")!;
        Assert.Equal(("comfort", reportedAt, DeviceConnection.Online), (online.ReportedIndicatorMode, online.ReportedAtUtc, online.Connection));

        var eco = Fixtures.Mutate("mqtt-status-v1-valid-sim-online-connect.json", n =>
        {
            n["messageId"] = Guid.NewGuid().ToString();
            n["seq"] = 2;
            n["reason"] = "change";
            n["indicatorMode"] = "eco";
        });
        harness.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await harness.PublishAsync(Fixtures.StatusTopic(Orion), eco)).Accepted);
        Assert.Equal(("eco", harness.Time.GetUtcNow()), (harness.Indicators.FindByRoom("orion")!.ReportedIndicatorMode, harness.Indicators.FindByRoom("orion")!.ReportedAtUtc));

        // An LWT (no indicatorMode) keeps the last reported value; the connection becomes Offline.
        var lwt = Fixtures.Mutate("mqtt-status-v1-valid-sim-offline-lwt.json", n => n["messageId"] = Guid.NewGuid().ToString());
        Assert.True((await harness.PublishAsync(Fixtures.StatusTopic(Orion), lwt)).Accepted);
        var offline = harness.Indicators.FindByRoom("orion")!;
        Assert.Equal(("eco", DeviceConnection.Offline), (offline.ReportedIndicatorMode, offline.Connection));
    }

    [Fact]
    public void Indicator_devices_are_the_active_registry_devices_and_Atlas_has_none()
    {
        var harness = new IngestionHarness(new RegisteredDevice { DeviceId = "sim-gone-01", RoomId = "gone", Active = false });

        var list = harness.Indicators.List();

        Assert.Equal(["cygnus", "lyra", "nova", "orion", "polaris", "vega"], list.Select(d => d.RoomId).ToArray());
        Assert.All(list, d => Assert.Equal(EvidenceClasses.Simulated, d.EvidenceClass));
        Assert.Null(harness.Indicators.FindByRoom("atlas"));
        Assert.Null(harness.Indicators.FindByRoom("gone"));
    }
}

/// <summary>DT-02 / ET-09: command publisher — body, schema, topic, QoS 1, retain false, size, broker down, invalid target.</summary>
public sealed class IndicatorCommandPublisherTests
{
    private static readonly DateTimeOffset Issued = new(2026, 11, 27, 13, 10, 5, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> ValidCommandFixtures() => new(Fixtures.All("mqtt-command-v1-valid-*.json"));

    public static TheoryData<string> InvalidCommandFixtures() => new(
    [
        "mqtt-command-v1-invalid-c01-mode-off.json",
        "mqtt-command-v1-invalid-c02-type-setrelay.json",
    ]);

    [Theory]
    [MemberData(nameof(ValidCommandFixtures))]
    public void Command_schema_accepts_the_valid_fixtures(string fixture)
    {
        using var document = JsonDocument.Parse(Fixtures.Bytes(fixture));
        Assert.True(ContractSchemas.IsValid(ContractSchemas.Command, document.RootElement));
    }

    [Theory]
    [MemberData(nameof(InvalidCommandFixtures))]
    public void Command_schema_rejects_other_modes_and_other_actuation(string fixture)
    {
        using var document = JsonDocument.Parse(Fixtures.Bytes(fixture));
        Assert.False(ContractSchemas.IsValid(ContractSchemas.Command, document.RootElement));
    }

    [Theory]
    [InlineData(IndicatorMode.Eco, IndicatorCommandTrigger.Rule, 1, "eco", "rule")]
    [InlineData(IndicatorMode.Comfort, IndicatorCommandTrigger.Rule, 3, "comfort", "rule")]
    [InlineData(IndicatorMode.Comfort, IndicatorCommandTrigger.Resync, 1, "comfort", "resync")]
    public async Task Published_body_is_exactly_the_command_contract_on_the_device_topic(IndicatorMode mode, IndicatorCommandTrigger trigger, int attempt, string wireMode, string wireTrigger)
    {
        var (publisher, transport, _) = Create(connected: true);
        var command = Command("orion", "sim-orion-01", mode, attempt, trigger);

        var outcome = await publisher.PublishAsync(command, Ct);

        Assert.Equal(IndicatorPublishOutcome.Published, outcome);
        var (topic, payload) = Assert.Single(transport.Sent);
        Assert.Equal("spacepulse/v1/aau/devices/sim-orion-01/cmd", topic);
        Assert.True(payload.Length <= 1024);
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        Assert.True(ContractSchemas.IsValid(ContractSchemas.Command, root));
        Assert.Equal(
            ["schemaVersion", "commandId", "deviceId", "type", "params", "issuedAt", "expiresAt", "attempt", "trigger"],
            root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("setIndicatorMode", root.GetProperty("type").GetString());
        Assert.Equal(wireMode, root.GetProperty("params").GetProperty("mode").GetString());
        Assert.Equal(wireTrigger, root.GetProperty("trigger").GetString());
        Assert.Equal(attempt, root.GetProperty("attempt").GetInt32());
        Assert.Equal("2026-11-27T13:10:05.000Z", root.GetProperty("issuedAt").GetString());
        Assert.Equal("2026-11-27T13:10:25.000Z", root.GetProperty("expiresAt").GetString());
        Assert.Equal(command.CommandId, root.GetProperty("commandId").GetGuid());
    }

    [Fact]
    public async Task Broker_not_ready_is_BrokerUnavailable_without_publish()
    {
        var (publisher, transport, _) = Create(connected: false);

        var outcome = await publisher.PublishAsync(Command("orion", "sim-orion-01", IndicatorMode.Eco), Ct);

        Assert.Equal(IndicatorPublishOutcome.BrokerUnavailable, outcome);
        Assert.Empty(transport.Sent);
    }

    [Fact]
    public async Task Transport_failure_is_BrokerUnavailable()
    {
        var (publisher, transport, _) = Create(connected: true);
        transport.Succeed = false;

        Assert.Equal(IndicatorPublishOutcome.BrokerUnavailable, await publisher.PublishAsync(Command("orion", "sim-orion-01", IndicatorMode.Eco), Ct));
    }

    [Theory]
    [InlineData("atlas", "sim-atlas-01")] // no registry device (Atlas never commanded)
    [InlineData("lyra", "sim-orion-01")] // device of another room
    [InlineData("orion", "sim-retired-01")] // inactive device
    public async Task Only_the_rooms_active_registry_device_can_be_addressed(string roomId, string deviceId)
    {
        var (publisher, transport, _) = Create(connected: true);

        var outcome = await publisher.PublishAsync(Command(roomId, deviceId, IndicatorMode.Eco), Ct);

        Assert.Equal(IndicatorPublishOutcome.Invalid, outcome);
        Assert.Empty(transport.Sent);
    }

    [Theory]
    [InlineData(0)] // expiresAt = issuedAt
    [InlineData(4)] // attempt outside 1–3
    public async Task Invalid_command_values_are_refused(int variant)
    {
        var (publisher, transport, logs) = Create(connected: true);
        var command = variant == 0
            ? Command("orion", "sim-orion-01", IndicatorMode.Eco) with { ExpiresAtUtc = Issued }
            : Command("orion", "sim-orion-01", IndicatorMode.Eco, attempt: 4);

        Assert.Equal(IndicatorPublishOutcome.Invalid, await publisher.PublishAsync(command, Ct));
        Assert.Empty(transport.Sent);
        Assert.Contains(logs.Entries, e => e.Contains("invalid", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Real_mqtt_publish_uses_qos1_and_never_retains()
    {
        // In-process broker (MQTTnet.Server): the transport's message reaches a subscriber with QoS 1 and retain=false.
        var port = FreeTcpPort();
        var serverOptions = new MQTTnet.Server.MqttServerOptionsBuilder().WithDefaultEndpoint().WithDefaultEndpointBoundIPAddress(System.Net.IPAddress.Loopback).WithDefaultEndpointPort(port).Build();
        using var broker = new MQTTnet.Server.MqttServerFactory().CreateMqttServer(serverOptions);
        MQTTnet.MqttApplicationMessage? intercepted = null;
        broker.InterceptingPublishAsync += e =>
        {
            intercepted = e.ApplicationMessage;
            return Task.CompletedTask;
        };
        await broker.StartAsync();
        using var client = new MQTTnet.MqttClientFactory().CreateMqttClient();
        await client.ConnectAsync(new MQTTnet.MqttClientOptionsBuilder().WithTcpServer("127.0.0.1", port).WithClientId("pub-test").Build(), Ct);
        var transport = new Jobs.MqttPublishTransport();
        transport.Attach(client);
        try
        {
            Assert.True(await transport.PublishAsync("spacepulse/v1/aau/devices/sim-orion-01/cmd", Encoding.UTF8.GetBytes("{}"), Ct));
            Assert.NotNull(intercepted);
            Assert.Equal(MQTTnet.Protocol.MqttQualityOfServiceLevel.AtLeastOnce, intercepted!.QualityOfServiceLevel);
            Assert.False(intercepted.Retain);

            transport.Detach();
            Assert.False(await transport.PublishAsync("spacepulse/v1/aau/devices/sim-orion-01/cmd", Encoding.UTF8.GetBytes("{}"), Ct));
        }
        finally
        {
            await client.DisconnectAsync(new MQTTnet.MqttClientDisconnectOptions(), Ct);
            await broker.StopAsync();
        }
    }

    private static IndicatorCommand Command(string roomId, string deviceId, IndicatorMode mode, int attempt = 1, IndicatorCommandTrigger trigger = IndicatorCommandTrigger.Rule) =>
        new(Guid.NewGuid(), roomId, deviceId, mode, Issued, Issued.AddSeconds(20), attempt, trigger);

    private static (Jobs.IndicatorCommandPublisher Publisher, RecordingTransport Transport, ListLoggerProvider Logs) Create(bool connected)
    {
        var registry = new Application.DeviceRegistry();
        registry.Load(DeviceSeed.Create().Append(new RegisteredDevice { DeviceId = "sim-retired-01", RoomId = "orion", Active = false }));
        var state = new Jobs.MqttConnectionState();
        state.Set(connected);
        var transport = new RecordingTransport();
        var logs = new ListLoggerProvider();
        var publisher = new Jobs.IndicatorCommandPublisher(registry, state, transport, new Microsoft.Extensions.Logging.LoggerFactory([logs]).CreateLogger<Jobs.IndicatorCommandPublisher>());
        return (publisher, transport, logs);
    }

    private static int FreeTcpPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class RecordingTransport : Jobs.IMqttPublishTransport
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(string Topic, byte[] Payload)> sent = new();

        public bool Succeed { get; set; } = true;

        public IReadOnlyList<(string Topic, byte[] Payload)> Sent => sent.ToArray();

        public Task<bool> PublishAsync(string topic, byte[] payload, CancellationToken cancellationToken)
        {
            if (Succeed)
            {
                sent.Enqueue((topic, payload));
            }

            return Task.FromResult(Succeed);
        }
    }
}
