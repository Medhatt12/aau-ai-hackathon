using System.Buffers;
using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MQTTnet;
using MQTTnet.Exceptions;
using MQTTnet.Formatter;
using MQTTnet.Protocol;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.DeviceIntegration.Jobs;

/// <summary><c>SpacePulse:Mqtt:*</c> (guidelines §9). Password comes from env (<c>SpacePulse__Mqtt__Password</c>).</summary>
internal sealed class MqttOptions
{
    public const string SectionName = "SpacePulse:Mqtt";

    /// <summary>Disable the adapter (tests / running without a broker). Default true.</summary>
    public bool Enabled { get; set; } = true;

    [Required]
    public string Host { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 1883;

    public string? Username { get; set; }

    public string? Password { get; set; }

    [Required]
    public string ClientId { get; set; } = "spacepulse-backend";
}

/// <summary>SEC-01: with the adapter enabled and a username set, the password must satisfy <see cref="SecretPolicy"/>.</summary>
internal sealed class MqttOptionsValidator : IValidateOptions<MqttOptions>
{
    public ValidateOptionsResult Validate(string? name, MqttOptions options) =>
        options.Enabled && !string.IsNullOrEmpty(options.Username) && !SecretPolicy.IsAcceptable(options.Password)
            ? ValidateOptionsResult.Fail(SecretPolicy.FailureMessage($"{MqttOptions.SectionName}:Password"))
            : ValidateOptionsResult.Success;
}

internal sealed class MqttConnectionState : IMqttConnectionState
{
    private volatile bool ready;

    public bool IsConnectedAndSubscribed => ready;

    public void Set(bool value) => ready = value;
}

/// <summary>
/// MQTTnet 5 adapter (ADR-0006): persistent session (clean session = false), QoS 1 subscriptions to status +
/// telemetry wildcards, own reconnect loop with exponential backoff (1 s … 30 s; MQTTnet 5 has no ManagedClient).
/// Keep-alive 10 s + 10 s timeout ⇒ a silently lost broker is detected well within 30 s.
/// </summary>
internal sealed partial class MqttAdapterService(
    IOptions<MqttOptions> options,
    IDeviceMessageSink sink,
    MqttConnectionState connectionState,
    IOccupancyIngestion occupancy,
    MqttPublishTransport publishTransport,
    TimeProvider timeProvider,
    ILogger<MqttAdapterService> logger) : BackgroundService
{
    private static readonly TimeSpan SupervisionInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    private CancellationToken stopping;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        stopping = stoppingToken;
        var settings = options.Value;
        if (!settings.Enabled)
        {
            // ARCH-DEC-ITER02-21a: without a broker (tests only) ingestion counts as listening since process start.
            occupancy.ReportListening(timeProvider.GetUtcNow());
            LogDisabled(logger);
            return;
        }

        var factory = new MqttClientFactory();
        using var client = factory.CreateMqttClient();
        client.ApplicationMessageReceivedAsync += OnMessageAsync;
        client.DisconnectedAsync += e =>
        {
            if (connectionState.IsConnectedAndSubscribed)
            {
                LogDisconnected(logger, e.Reason.ToString());
            }

            SetListening(false);
            return Task.CompletedTask;
        };

        var builder = new MqttClientOptionsBuilder()
            .WithTcpServer(settings.Host, settings.Port)
            .WithClientId(settings.ClientId)
            .WithProtocolVersion(MqttProtocolVersion.V311)
            .WithCleanSession(false)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(10))
            .WithTimeout(TimeSpan.FromSeconds(10));
        if (!string.IsNullOrEmpty(settings.Username))
        {
            builder = builder.WithCredentials(settings.Username, settings.Password);
        }

        var clientOptions = builder.Build();
        var backoff = MinBackoff;

        // Outgoing commands (FEAT-007) use this client; publishing happens only from the Energy engine, never from
        // OnMessageAsync (MQTTnet processes PUBACK on the receive loop, design §2).
        publishTransport.Attach(client);
        try
        {
            await SuperviseAsync(client, clientOptions, backoff, stoppingToken);
        }
        finally
        {
            publishTransport.Detach();
        }
    }

    private async Task SuperviseAsync(IMqttClient client, MqttClientOptions clientOptions, TimeSpan backoff, CancellationToken stoppingToken)
    {
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!client.IsConnected || !connectionState.IsConnectedAndSubscribed)
            {
                SetListening(false);
                try
                {
                    if (client.IsConnected)
                    {
                        await client.DisconnectAsync(new MqttClientDisconnectOptions(), stoppingToken);
                    }

                    await client.ConnectAsync(clientOptions, stoppingToken);
                    await SubscribeAsync(client, stoppingToken);
                    SetListening(true);
                    backoff = MinBackoff;
                    LogConnected(logger, settings.Host, settings.Port);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (ex is MqttCommunicationException or InvalidOperationException or OperationCanceledException or IOException or System.Net.Sockets.SocketException)
                {
                    LogConnectFailed(logger, ex.GetType().Name, backoff.TotalSeconds);
                    await DelayAsync(backoff, stoppingToken);
                    backoff = TimeSpan.FromTicks(Math.Min(backoff.Ticks * 2, MaxBackoff.Ticks));
                    continue;
                }
            }

            await DelayAsync(SupervisionInterval, stoppingToken);
        }

        SetListening(false);
        if (client.IsConnected)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await client.DisconnectAsync(new MqttClientDisconnectOptions(), timeout.Token);
            }
            catch (Exception ex) when (ex is MqttCommunicationException or OperationCanceledException)
            {
                LogConnectFailed(logger, ex.GetType().Name, 0);
            }
        }
    }

    private static async Task SubscribeAsync(IMqttClient client, CancellationToken cancellationToken)
    {
        var subscribe = new MqttClientSubscribeOptionsBuilder();
        foreach (var topic in DeviceIngestionPipeline.SubscriptionTopics)
        {
            subscribe = subscribe.WithTopicFilter(topic, MqttQualityOfServiceLevel.AtLeastOnce);
        }

        var result = await client.SubscribeAsync(subscribe.Build(), cancellationToken);
        if (result.Items.Count != DeviceIngestionPipeline.SubscriptionTopics.Count
            || result.Items.Any(i => i.ResultCode is not (MqttClientSubscribeResultCode.GrantedQoS0 or MqttClientSubscribeResultCode.GrantedQoS1 or MqttClientSubscribeResultCode.GrantedQoS2)))
        {
            throw new InvalidOperationException("MQTT subscription was not acknowledged by the broker.");
        }
    }

    /// <summary>
    /// Connected + subscriptions acknowledged ⇔ listening (ARCH-DEC-ITER02-21a): every transition to true restarts the
    /// listening clock; every transition to false (disconnect, failed resubscribe, shutdown) reports <c>null</c>.
    /// </summary>
    private void SetListening(bool value)
    {
        var wasListening = connectionState.IsConnectedAndSubscribed;
        connectionState.Set(value);
        if (value && !wasListening)
        {
            occupancy.ReportListening(timeProvider.GetUtcNow());
        }
        else if (!value && wasListening)
        {
            occupancy.ReportListening(null);
        }
    }

    private async Task OnMessageAsync(MqttApplicationMessageReceivedEventArgs e)
    {
        try
        {
            // Awaited: MQTTnet dispatches application messages sequentially per client, so per-device order is preserved
            // (design §1.4; concurrent processing must not be enabled).
            var message = e.ApplicationMessage;
            await sink.HandleAsync(new DeviceMessage(message.Topic, message.Payload.ToArray(), message.Retain), stopping);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Never let one message kill the client loop; log type only (no payload).
            LogHandlerFailed(logger, ex.GetType().Name);
        }
    }

    private async Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, timeProvider, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // shutdown requested; loop condition exits
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "MQTT adapter disabled by configuration (SpacePulse:Mqtt:Enabled=false)")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "MQTT connected to {Host}:{Port} and subscriptions acknowledged")]
    private static partial void LogConnected(ILogger logger, string host, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MQTT disconnected ({Reason})")]
    private static partial void LogDisconnected(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MQTT connect/subscribe failed ({ErrorType}); retrying in {BackoffSeconds} s")]
    private static partial void LogConnectFailed(ILogger logger, string errorType, double backoffSeconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "MQTT message handler failed ({ErrorType})")]
    private static partial void LogHandlerFailed(ILogger logger, string errorType);
}
