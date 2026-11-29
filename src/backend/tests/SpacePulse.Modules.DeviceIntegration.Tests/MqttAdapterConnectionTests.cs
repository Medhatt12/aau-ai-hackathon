using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Protocol;
using MQTTnet.Server;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.DeviceIntegration.Jobs;
using Xunit;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>
/// OT-01 / CR-06(b): MQTT adapter connection-state transitions against an in-process MQTTnet broker (test-only package
/// <c>MQTTnet.Server</c>), plus the listening report of ARCH-DEC-ITER02-21a.
/// </summary>
public sealed class MqttAdapterConnectionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Adapter_is_ready_after_subscribe_not_ready_when_broker_stops_and_ready_again_after_restart()
    {
        var port = FreePort();
        MqttServer? broker = await StartBrokerAsync(port);
        using var adapter = new AdapterUnderTest(port);
        try
        {
            await adapter.StartAsync();

            // connected + subscriptions acknowledged ⇒ ready and listening
            await WaitUntilAsync(() => adapter.State.IsConnectedAndSubscribed, "initial connect");
            var firstSince = Assert.Single(adapter.Occupancy.ListeningReports);
            Assert.NotNull(firstSince);

            // the transport really delivers into the awaited sink
            await PublishAsync(port, Fixtures.StatusTopic("sim-orion-01"), "hello");
            await WaitUntilAsync(() => adapter.Sink.Topics.Contains(Fixtures.StatusTopic("sim-orion-01")), "message delivery");

            // broker stopped ⇒ not ready, listening reset
            await broker.StopAsync();
            broker.Dispose();
            broker = null;
            await WaitUntilAsync(() => !adapter.State.IsConnectedAndSubscribed, "disconnect detection");
            await WaitUntilAsync(() => adapter.Occupancy.ListeningReports.Count >= 2, "listening reset");
            Assert.Null(adapter.Occupancy.ListeningReports[1]);

            // broker restarted ⇒ ready again after backoff, with a new listening start
            broker = await StartBrokerAsync(port);
            await WaitUntilAsync(() => adapter.State.IsConnectedAndSubscribed, "reconnect after backoff");
            await WaitUntilAsync(() => adapter.Occupancy.ListeningReports[^1] is not null, "listening restart");
            var secondSince = adapter.Occupancy.ListeningReports[^1];
            Assert.True(secondSince > firstSince);
        }
        finally
        {
            await adapter.StopAsync();
            if (broker is not null)
            {
                await broker.StopAsync();
                broker.Dispose();
            }
        }

        // shutdown ⇒ not ready, listening reset
        Assert.False(adapter.State.IsConnectedAndSubscribed);
        Assert.Null(adapter.Occupancy.ListeningReports[^1]);
    }

    [Fact]
    public async Task Refused_subscription_keeps_the_adapter_not_ready()
    {
        var port = FreePort();
        var subscribeAttempts = 0;
        using var broker = await StartBrokerAsync(port, server => server.InterceptingSubscriptionAsync += e =>
        {
            Interlocked.Increment(ref subscribeAttempts);
            e.Response.ReasonCode = MqttSubscribeReasonCode.NotAuthorized;
            return Task.CompletedTask;
        });
        using var adapter = new AdapterUnderTest(port);
        try
        {
            await adapter.StartAsync();

            await WaitUntilAsync(() => Volatile.Read(ref subscribeAttempts) >= 2, "subscription attempts");

            Assert.False(adapter.State.IsConnectedAndSubscribed);
            Assert.Empty(adapter.Occupancy.ListeningReports); // never listening
        }
        finally
        {
            await adapter.StopAsync();
            await broker.StopAsync();
        }
    }

    [Fact]
    public async Task Unreachable_broker_keeps_the_adapter_not_ready()
    {
        using var adapter = new AdapterUnderTest(FreePort());
        try
        {
            await adapter.StartAsync();
            await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);

            Assert.False(adapter.State.IsConnectedAndSubscribed);
            Assert.Empty(adapter.Occupancy.ListeningReports);
        }
        finally
        {
            await adapter.StopAsync();
        }
    }

    [Fact]
    public async Task Disabled_adapter_reports_listening_since_process_start()
    {
        var time = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(IngestionHarness.Start);
        using var adapter = new AdapterUnderTest(1883, enabled: false, time);

        await adapter.StartAsync();
        await WaitUntilAsync(() => adapter.Occupancy.ListeningReports.Count == 1, "listening report");
        await adapter.StopAsync();

        Assert.Equal([IngestionHarness.Start], adapter.Occupancy.ListeningReports);
        Assert.False(adapter.State.IsConnectedAndSubscribed);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<MqttServer> StartBrokerAsync(int port, Action<MqttServer>? configure = null)
    {
        var options = new MqttServerOptionsBuilder()
            .WithDefaultEndpoint()
            .WithDefaultEndpointBoundIPAddress(IPAddress.Loopback)
            .WithDefaultEndpointPort(port)
            .Build();
        var server = new MqttServerFactory().CreateMqttServer(options);
        configure?.Invoke(server);
        await server.StartAsync();
        return server;
    }

    private static async Task PublishAsync(int port, string topic, string payload)
    {
        using var client = new MqttClientFactory().CreateMqttClient();
        await client.ConnectAsync(new MqttClientOptionsBuilder().WithTcpServer("127.0.0.1", port).WithClientId($"pub-{Guid.NewGuid():N}").Build(), Ct);
        await client.PublishAsync(
            new MqttApplicationMessageBuilder().WithTopic(topic).WithPayload(Encoding.UTF8.GetBytes(payload)).WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce).Build(),
            Ct);
        await client.DisconnectAsync(new MqttClientDisconnectOptions(), Ct);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"Timed out waiting for {what}.");
            }

            await Task.Delay(50, Ct);
        }
    }

    /// <summary>The production <see cref="MqttAdapterService"/> wired to a recording sink and a recording Occupancy side.</summary>
    private sealed class AdapterUnderTest : IDisposable
    {
        private readonly MqttAdapterService service;

        public AdapterUnderTest(int port, bool enabled = true, TimeProvider? time = null)
        {
            var options = Options.Create(new MqttOptions
            {
                Enabled = enabled,
                Host = "127.0.0.1",
                Port = port,
                ClientId = $"spacepulse-test-{Guid.NewGuid():N}",
            });
            service = new MqttAdapterService(options, Sink, State, Occupancy, Transport, time ?? TimeProvider.System, new LoggerFactory([Logs]).CreateLogger<MqttAdapterService>());
        }

        public MqttPublishTransport Transport { get; } = new();

        public RecordingSink Sink { get; } = new();

        public MqttConnectionState State { get; } = new();

        public RecordingOccupancyIngestion Occupancy { get; } = new();

        public ListLoggerProvider Logs { get; } = new();

        public Task StartAsync() => service.StartAsync(Ct);

        public async Task StopAsync()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await service.StopAsync(timeout.Token);
        }

        public void Dispose() => service.Dispose();
    }

    private sealed class RecordingSink : IDeviceMessageSink
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> topics = new();

        public IReadOnlyCollection<string> Topics => topics.ToArray();

        public Task<IngestionResult> HandleAsync(DeviceMessage message, CancellationToken cancellationToken)
        {
            topics.Enqueue(message.Topic);
            return Task.FromResult(IngestionResult.Ok("sim-orion-01"));
        }
    }
}
