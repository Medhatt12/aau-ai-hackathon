using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MQTTnet;
using MQTTnet.Exceptions;
using MQTTnet.Protocol;
using SpacePulse.Modules.DeviceIntegration.Application;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Ingestion;

namespace SpacePulse.Modules.DeviceIntegration.Jobs;

/// <summary>Outgoing MQTT transport (seam for tests). <c>true</c> ⇔ the broker acknowledged the QoS 1 publish (PUBACK).</summary>
internal interface IMqttPublishTransport
{
    Task<bool> PublishAsync(string topic, byte[] payload, CancellationToken cancellationToken);
}

/// <summary>
/// Publishes on the adapter's client (attached by <see cref="MqttAdapterService"/> for its lifetime): QoS 1, retain false,
/// 2 s PUBACK timeout (design §2). Not connected / timeout / transport error ⇒ <c>false</c>.
/// </summary>
internal sealed class MqttPublishTransport : IMqttPublishTransport
{
    private static readonly TimeSpan PubAckTimeout = TimeSpan.FromSeconds(2);
    private volatile IMqttClient? client;

    public void Attach(IMqttClient value) => client = value;

    public void Detach() => client = null;

    public async Task<bool> PublishAsync(string topic, byte[] payload, CancellationToken cancellationToken)
    {
        var current = client;
        if (current is null || !current.IsConnected)
        {
            return false;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PubAckTimeout);
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false)
            .Build();
        try
        {
            var result = await current.PublishAsync(message, timeout.Token);
            return result.IsSuccess;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false; // PUBACK timeout
        }
        catch (Exception ex) when (ex is MqttCommunicationException or InvalidOperationException or ObjectDisposedException)
        {
            return false;
        }
    }
}

/// <summary>
/// <see cref="IIndicatorCommandPublisher"/> (ARCH-DEC-ITER04-12, BR-025): only <c>setIndicatorMode</c> eco|comfort, only to the
/// room's active registry device, body built from typed values and validated against <c>mqtt-command-v1.schema.json</c>
/// (+ 1024-byte limit, <c>expiresAt &gt; issuedAt</c>) before publish. Broker not ready ⇒ <see cref="IndicatorPublishOutcome.BrokerUnavailable"/>.
/// </summary>
internal sealed partial class IndicatorCommandPublisher(
    DeviceRegistry registry,
    IMqttConnectionState connection,
    IMqttPublishTransport transport,
    ILogger<IndicatorCommandPublisher> logger) : IIndicatorCommandPublisher
{
    public const int MaxPayloadBytes = 1024;

    private static readonly Meter Meter = new("SpacePulse.DeviceIntegration");
    private static readonly Counter<long> Published = Meter.CreateCounter<long>("mqtt_commands_published_total");

    public async Task<IndicatorPublishOutcome> PublishAsync(IndicatorCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var device = registry.Find(command.DeviceId);
        if (device is null || !device.Active || !string.Equals(device.RoomId, command.RoomId, StringComparison.Ordinal))
        {
            LogInvalid(logger, command.CommandId, command.DeviceId, "unknown_device");
            return IndicatorPublishOutcome.Invalid;
        }

        var payload = BuildPayload(command);
        if (!IsValid(command, payload))
        {
            LogInvalid(logger, command.CommandId, command.DeviceId, "schema");
            return IndicatorPublishOutcome.Invalid;
        }

        if (!connection.IsConnectedAndSubscribed)
        {
            LogBrokerUnavailable(logger, command.CommandId, command.DeviceId, command.Attempt);
            return IndicatorPublishOutcome.BrokerUnavailable;
        }

        if (!await transport.PublishAsync(DeviceIngestionPipeline.CommandTopic(device.DeviceId), payload, ct))
        {
            LogBrokerUnavailable(logger, command.CommandId, command.DeviceId, command.Attempt);
            return IndicatorPublishOutcome.BrokerUnavailable;
        }

        Published.Add(1, new KeyValuePair<string, object?>("mode", WireMode(command.Mode)));
        LogPublished(logger, command.CommandId, command.DeviceId, command.Mode, command.Attempt, command.Trigger);
        return IndicatorPublishOutcome.Published;
    }

    /// <summary>Exactly the mqtt:command@v1 body (§3) — typed values only, no free text.</summary>
    internal static byte[] BuildPayload(IndicatorCommand command)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("schemaVersion", "1.0");
            writer.WriteString("commandId", command.CommandId.ToString("D", CultureInfo.InvariantCulture));
            writer.WriteString("deviceId", command.DeviceId);
            writer.WriteString("type", "setIndicatorMode");
            writer.WriteStartObject("params");
            writer.WriteString("mode", WireMode(command.Mode));
            writer.WriteEndObject();
            writer.WriteString("issuedAt", WireTime(command.IssuedAtUtc));
            writer.WriteString("expiresAt", WireTime(command.ExpiresAtUtc));
            writer.WriteNumber("attempt", command.Attempt);
            writer.WriteString("trigger", WireTrigger(command.Trigger));
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    internal static bool IsValid(IndicatorCommand command, byte[] payload)
    {
        if (payload.Length > MaxPayloadBytes || command.ExpiresAtUtc <= command.IssuedAtUtc)
        {
            return false;
        }

        using var document = JsonDocument.Parse(payload);
        return ContractSchemas.IsValid(ContractSchemas.Command, document.RootElement);
    }

    internal static string WireMode(IndicatorMode mode) => mode == IndicatorMode.Eco ? "eco" : "comfort";

    private static string WireTrigger(IndicatorCommandTrigger trigger) => trigger == IndicatorCommandTrigger.Resync ? "resync" : "rule";

    private static string WireTime(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Information, Message = "Indicator command published: commandId={CommandId} deviceId={DeviceId} mode={Mode} attempt={Attempt} trigger={Trigger}")]
    private static partial void LogPublished(ILogger logger, Guid commandId, string deviceId, IndicatorMode mode, int attempt, IndicatorCommandTrigger trigger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Indicator command not published (broker unavailable): commandId={CommandId} deviceId={DeviceId} attempt={Attempt}")]
    private static partial void LogBrokerUnavailable(ILogger logger, Guid commandId, string deviceId, int attempt);

    [LoggerMessage(Level = LogLevel.Error, Message = "Indicator command refused as invalid: commandId={CommandId} deviceId={DeviceId} reason={Reason}")]
    private static partial void LogInvalid(ILogger logger, Guid commandId, string deviceId, string reason);
}
