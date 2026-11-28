using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks;
using SpacePulse.Modules.DeviceIntegration.Application;
using SpacePulse.Modules.DeviceIntegration.Domain;

namespace SpacePulse.Modules.DeviceIntegration.Ingestion;

/// <summary>One inbound MQTT application message (transport-agnostic so ingestion is testable in memory).</summary>
/// <param name="Topic">MQTT topic.</param>
/// <param name="Payload">Raw UTF-8 JSON payload.</param>
/// <param name="Retained">Broker retain flag. ITER-01: retained replay must not set occupancy.</param>
// ITER-01: retained replay must not set occupancy
internal sealed record DeviceMessage(string Topic, ReadOnlyMemory<byte> Payload, bool Retained = false);

internal sealed record IngestionResult(bool Accepted, string? RejectReason, string? DeviceId)
{
    public static IngestionResult Ok(string deviceId) => new(true, null, deviceId);

    public static IngestionResult Reject(string reason, string? deviceId) => new(false, reason, deviceId);
}

/// <summary>Reject reason codes (mqtt:telemetry@v1 §4).</summary>
internal static class RejectReasons
{
    public const string Topic = "topic";
    public const string Oversize = "oversize";
    public const string Malformed = "malformed";
    public const string Schema = "schema";
    public const string Identity = "identity";
    public const string UnknownDevice = "unknown_device";
    public const string RoomMismatch = "room_mismatch";
    public const string SourceMismatch = "source_mismatch";
    public const string Duplicate = "duplicate";
    public const string OutOfOrder = "out_of_order";
    public const string StaleBoot = "stale_boot";
}

/// <summary>Consumer of device messages; the MQTT adapter is the production source.</summary>
internal interface IDeviceMessageSink
{
    IngestionResult Handle(DeviceMessage message);
}

/// <summary>
/// ITER-00 ingress pipeline for status + telemetry: size → topic → JSON → schema → identity → registry
/// (active, room, source) → duplicate → ordering → apply (lastSeen = backend receipt time, software version,
/// last status). Occupancy derivation is ITER-01+.
/// </summary>
internal sealed partial class DeviceIngestionPipeline(
    DeviceRegistry registry,
    DeviceStateStore store,
    TimeProvider timeProvider,
    ILogger<DeviceIngestionPipeline> logger) : IDeviceMessageSink
{
    public const int MaxPayloadBytes = 2048;
    private const int DedupCapacityPerDevice = 1000;
    private const int RetiredBootCapacity = 16;
    private static readonly TimeSpan DedupWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MaxClockSkew = TimeSpan.FromSeconds(5);

    private static readonly Meter Meter = new("SpacePulse.DeviceIntegration");
    private static readonly Counter<long> Rejected = Meter.CreateCounter<long>("mqtt_rejected_total");
    private static readonly Counter<long> AcceptedCounter = Meter.CreateCounter<long>("mqtt_accepted_total");

    private readonly Lock gate = new();
    private readonly Dictionary<string, DeviceTracking> tracking = new(StringComparer.Ordinal);

    private enum Kind
    {
        Status,
        Telemetry,
    }

    public IngestionResult Handle(DeviceMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var receivedAt = timeProvider.GetUtcNow();

        if (!TryParseTopic(message.Topic, out var topicDeviceId, out var kind))
        {
            return Reject(RejectReasons.Topic, null);
        }

        if (message.Payload.Length > MaxPayloadBytes)
        {
            return Reject(RejectReasons.Oversize, topicDeviceId);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(message.Payload);
        }
        catch (JsonException)
        {
            return Reject(RejectReasons.Malformed, topicDeviceId);
        }

        using (document)
        {
            var root = document.RootElement;
            if (!ContractSchemas.IsValid(kind == Kind.Status ? ContractSchemas.Status : ContractSchemas.Telemetry, root))
            {
                return Reject(RejectReasons.Schema, topicDeviceId);
            }

            var envelope = Envelope.Read(root);
            if (!string.Equals(envelope.DeviceId, topicDeviceId, StringComparison.Ordinal))
            {
                return Reject(RejectReasons.Identity, topicDeviceId);
            }

            var device = registry.Find(envelope.DeviceId);
            if (device is null || !device.Active)
            {
                return Reject(RejectReasons.UnknownDevice, topicDeviceId);
            }

            if (!string.Equals(envelope.RoomId, device.RoomId, StringComparison.Ordinal))
            {
                return Reject(RejectReasons.RoomMismatch, topicDeviceId);
            }

            if (!string.Equals(envelope.Source, device.ExpectedSource, StringComparison.Ordinal))
            {
                return Reject(RejectReasons.SourceMismatch, topicDeviceId);
            }

            var isOffline = kind == Kind.Status && envelope.State == "offline";
            var isLwt = isOffline && envelope.Reason == "lwt";
            var eventTime = envelope.TimeSynced && (envelope.DeviceTime - receivedAt).Duration() <= MaxClockSkew
                ? envelope.DeviceTime
                : receivedAt;

            lock (gate)
            {
                if (!tracking.TryGetValue(envelope.DeviceId, out var track))
                {
                    track = new DeviceTracking();
                    tracking[envelope.DeviceId] = track;
                }

                if (!track.TryRemember(envelope.MessageId, receivedAt))
                {
                    return Reject(RejectReasons.Duplicate, topicDeviceId);
                }

                var orderingReject = track.CheckOrdering(kind, envelope.BootId, envelope.Seq, eventTime, isLwt);
                if (orderingReject is not null)
                {
                    return Reject(orderingReject, topicDeviceId);
                }

                var previous = store.Get(envelope.DeviceId);
                var lastStatusOffline = kind == Kind.Status ? isOffline : previous?.LastStatusOffline ?? false;
                store.Set(envelope.DeviceId, new DeviceRuntimeState(receivedAt, envelope.SoftwareVersion, lastStatusOffline));
            }
        }

        AcceptedCounter.Add(1, new KeyValuePair<string, object?>("kind", kind == Kind.Status ? "status" : "telemetry"));
        return IngestionResult.Ok(topicDeviceId);
    }

    /// <summary>Topic filters the adapter subscribes to (never <c>#</c>).</summary>
    public static IReadOnlyList<string> SubscriptionTopics { get; } =
    [
        $"spacepulse/v1/{Organization.MqttOrgId}/devices/+/status",
        $"spacepulse/v1/{Organization.MqttOrgId}/devices/+/telemetry",
    ];

    private static bool TryParseTopic(string topic, out string deviceId, out Kind kind)
    {
        deviceId = string.Empty;
        kind = Kind.Status;
        var parts = topic.Split('/');
        if (parts.Length != 6 || parts[0] != "spacepulse" || parts[1] != "v1" || parts[2] != Organization.MqttOrgId || parts[3] != "devices"
            || !DeviceIdPattern().IsMatch(parts[4]))
        {
            return false;
        }

        switch (parts[5])
        {
            case "status":
                kind = Kind.Status;
                break;
            case "telemetry":
                kind = Kind.Telemetry;
                break;
            default:
                return false;
        }

        deviceId = parts[4];
        return true;
    }

    private IngestionResult Reject(string reason, string? deviceId)
    {
        Rejected.Add(1, new KeyValuePair<string, object?>("reason", reason));
        if (reason == RejectReasons.Duplicate)
        {
            LogDuplicate(logger, deviceId ?? "-");
        }
        else
        {
            // Reason code + (pattern-validated) deviceId only; never the payload (guidelines §4).
            LogRejected(logger, reason, deviceId ?? "-");
        }

        return IngestionResult.Reject(reason, deviceId);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{2,47}$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceIdPattern();

    [LoggerMessage(Level = LogLevel.Warning, Message = "MQTT message rejected: reason={Reason} deviceId={DeviceId}")]
    private static partial void LogRejected(ILogger logger, string reason, string deviceId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "MQTT duplicate dropped: deviceId={DeviceId}")]
    private static partial void LogDuplicate(ILogger logger, string deviceId);

    private readonly record struct Envelope(
        Guid MessageId,
        string DeviceId,
        string RoomId,
        string Source,
        string SoftwareVersion,
        Guid BootId,
        long Seq,
        DateTimeOffset DeviceTime,
        bool TimeSynced,
        string? State,
        string? Reason)
    {
        // Only called after successful schema validation, so required members exist with valid formats.
        public static Envelope Read(JsonElement root) => new(
            root.GetProperty("messageId").GetGuid(),
            root.GetProperty("deviceId").GetString()!,
            root.GetProperty("roomId").GetString()!,
            root.GetProperty("source").GetString()!,
            root.GetProperty("softwareVersion").GetString()!,
            root.GetProperty("bootId").GetGuid(),
            root.GetProperty("seq").GetInt64(),
            DateTimeOffset.Parse(root.GetProperty("deviceTime").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
            root.GetProperty("timeSynced").GetBoolean(),
            root.TryGetProperty("state", out var state) ? state.GetString() : null,
            root.TryGetProperty("reason", out var reason) ? reason.GetString() : null);
    }

    /// <summary>Per-device dedup cache and boot/sequence ordering state (mqtt:telemetry@v1 §4 steps 5–6).</summary>
    private sealed class DeviceTracking
    {
        private readonly Queue<(Guid Id, DateTimeOffset At)> recent = new();
        private readonly HashSet<Guid> recentIds = [];
        private readonly Queue<Guid> retiredBoots = new();
        private readonly Dictionary<Kind, long> lastSeq = [];
        private Guid? currentBoot;
        private DateTimeOffset lastEventTime = DateTimeOffset.MinValue;

        public bool TryRemember(Guid messageId, DateTimeOffset now)
        {
            while (recent.Count > 0 && (recent.Count >= DedupCapacityPerDevice || now - recent.Peek().At > DedupWindow))
            {
                recentIds.Remove(recent.Dequeue().Id);
            }

            if (!recentIds.Add(messageId))
            {
                return false;
            }

            recent.Enqueue((messageId, now));
            return true;
        }

        public string? CheckOrdering(Kind kind, Guid bootId, long seq, DateTimeOffset eventTime, bool isLwt)
        {
            if (currentBoot == bootId)
            {
                if (isLwt)
                {
                    // LWT payloads are composed at connect time (seq 0, stale deviceTime): applied regardless of seq/time.
                    return null;
                }

                if (lastSeq.TryGetValue(kind, out var last) && seq <= last)
                {
                    return RejectReasons.OutOfOrder;
                }

                lastSeq[kind] = seq;
                lastEventTime = Max(lastEventTime, eventTime);
                return null;
            }

            if (retiredBoots.Contains(bootId) || (currentBoot is not null && eventTime <= lastEventTime))
            {
                return RejectReasons.StaleBoot;
            }

            if (currentBoot is { } previous)
            {
                retiredBoots.Enqueue(previous);
                if (retiredBoots.Count > RetiredBootCapacity)
                {
                    retiredBoots.Dequeue();
                }
            }

            currentBoot = bootId;
            lastSeq.Clear();
            if (!isLwt)
            {
                lastSeq[kind] = seq;
            }

            lastEventTime = Max(lastEventTime, eventTime);
            return null;
        }

        private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
    }
}
