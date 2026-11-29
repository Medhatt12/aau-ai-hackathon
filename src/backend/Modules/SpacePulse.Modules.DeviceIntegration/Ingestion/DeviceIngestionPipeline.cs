using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.DeviceIntegration.Application;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Domain;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.DeviceIntegration.Ingestion;

/// <summary>One inbound MQTT application message (transport-agnostic so ingestion is testable in memory).</summary>
/// <param name="Topic">MQTT topic.</param>
/// <param name="Payload">Raw UTF-8 JSON payload.</param>
/// <param name="Retained">
/// Broker retain flag: retained telemetry is rejected (<c>retained</c>, ARCH-DEC-ITER02-22); retained status never sets
/// occupancy and never writes evidence.
/// </param>
internal sealed record DeviceMessage(string Topic, ReadOnlyMemory<byte> Payload, bool Retained = false);

internal sealed record IngestionResult(bool Accepted, string? RejectReason, string? DeviceId)
{
    public static IngestionResult Ok(string deviceId) => new(true, null, deviceId);

    public static IngestionResult Reject(string reason, string? deviceId) => new(false, reason, deviceId);
}

/// <summary>Reject reason codes (mqtt:telemetry@v1 §4).</summary>
internal static class RejectReasons
{
    public const string Retained = "retained";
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

/// <summary>Consumer of device messages; the MQTT adapter is the production source (awaited per message, design §1.4).</summary>
internal interface IDeviceMessageSink
{
    Task<IngestionResult> HandleAsync(DeviceMessage message, CancellationToken cancellationToken);
}

/// <summary>
/// Ingress pipeline for status + telemetry (mqtt:telemetry@v1 §4): topic → retain flag (telemetry) → size → JSON → schema
/// → identity → registry (active, room, source) → duplicate → ordering → apply (lastSeen = backend receipt time,
/// software version, last status) → occupancy evidence (design §2.1): only registered, active, room-matching devices
/// ever reach <see cref="IOccupancyIngestion"/>.
/// Acks (mqtt:ack@v1 §3, FEAT-007): retained ⇒ <c>retained</c>; size/schema/identity/registry/dedup as telemetry; no
/// <c>seq</c> ordering; lastSeen updated; accepted acks are published as <see cref="IndicatorAckReceived"/> (the Energy
/// handler only enqueues — nothing is published to MQTT from this receive path, ARCH-DEC-ITER04-3).
/// </summary>
internal sealed partial class DeviceIngestionPipeline(
    DeviceRegistry registry,
    DeviceStateStore store,
    IOccupancyIngestion occupancy,
    IIntegrationEventPublisher events,
    IOptions<DeviceTimerOptions> timers,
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
        Ack,
    }

    public async Task<IngestionResult> HandleAsync(DeviceMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var (result, work) = Process(message, timeProvider.GetUtcNow());
        if (work is not null)
        {
            // Outside the registry/ordering lock. The adapter awaits each message, so per-device order is preserved.
            await work(occupancy, cancellationToken);
        }

        return result;
    }

    /// <summary>Validation and ordering (synchronous, under the tracking lock) plus the occupancy call to make, if any.</summary>
    private (IngestionResult Result, Func<IOccupancyIngestion, CancellationToken, Task>? Work) Process(DeviceMessage message, DateTimeOffset receivedAt)
    {
        if (!TryParseTopic(message.Topic, out var topicDeviceId, out var kind))
        {
            return (Reject(RejectReasons.Topic, null), null);
        }

        // Step 0 (ARCH-DEC-ITER02-22, SR-OCC-01): retained telemetry is rejected before any payload check; same for acks
        // (mqtt:ack@v1 §3 — a retained ack should never exist).
        if (kind is Kind.Telemetry or Kind.Ack && message.Retained)
        {
            return (Reject(RejectReasons.Retained, topicDeviceId), null);
        }

        if (message.Payload.Length > MaxPayloadBytes)
        {
            return (Reject(RejectReasons.Oversize, topicDeviceId), null);
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(message.Payload);
        }
        catch (JsonException)
        {
            return (Reject(RejectReasons.Malformed, topicDeviceId), null);
        }

        using (document)
        {
            var root = document.RootElement;
            var schema = kind switch
            {
                Kind.Status => ContractSchemas.Status,
                Kind.Telemetry => ContractSchemas.Telemetry,
                _ => ContractSchemas.Ack,
            };
            if (!ContractSchemas.IsValid(schema, root))
            {
                return (Reject(RejectReasons.Schema, topicDeviceId), null);
            }

            var envelope = Envelope.Read(root);
            if (!string.Equals(envelope.DeviceId, topicDeviceId, StringComparison.Ordinal))
            {
                return (Reject(RejectReasons.Identity, topicDeviceId), null);
            }

            var device = registry.Find(envelope.DeviceId);
            if (device is null || !device.Active)
            {
                return (Reject(RejectReasons.UnknownDevice, topicDeviceId), null);
            }

            if (!string.Equals(envelope.RoomId, device.RoomId, StringComparison.Ordinal))
            {
                return (Reject(RejectReasons.RoomMismatch, topicDeviceId), null);
            }

            if (!string.Equals(envelope.Source, device.ExpectedSource, StringComparison.Ordinal))
            {
                return (Reject(RejectReasons.SourceMismatch, topicDeviceId), null);
            }

            if (kind == Kind.Ack)
            {
                return ProcessAck(root, envelope, device, receivedAt, topicDeviceId);
            }

            var isOffline = kind == Kind.Status && envelope.State == "offline";
            var isLwt = isOffline && envelope.Reason == "lwt";
            var clockSkew = !envelope.TimeSynced || (envelope.DeviceTime - receivedAt).Duration() > MaxClockSkew;
            var eventTime = clockSkew ? receivedAt : envelope.DeviceTime;

            lock (gate)
            {
                if (!tracking.TryGetValue(envelope.DeviceId, out var track))
                {
                    track = new DeviceTracking();
                    tracking[envelope.DeviceId] = track;
                }

                if (!track.TryRemember(envelope.MessageId, receivedAt))
                {
                    return (Reject(RejectReasons.Duplicate, topicDeviceId), null); // normal QoS 1 redelivery: no evidence row
                }

                var orderingReject = track.CheckOrdering(kind, envelope.BootId, envelope.Seq, eventTime, isLwt);
                if (orderingReject is not null)
                {
                    var rejected = Reject(orderingReject, topicDeviceId);
                    if (message.Retained)
                    {
                        return (rejected, null); // retained replay is history, not live evidence
                    }

                    var incident = new QualityIncident(envelope.DeviceId, device.RoomId, envelope.BootId, receivedAt, orderingReject);
                    return (rejected, (sink, ct) => sink.RecordQualityIncidentAsync(incident, ct));
                }

                var previous = store.Get(envelope.DeviceId);
                var lastStatusOffline = kind == Kind.Status ? isOffline : previous?.LastStatusOffline ?? false;

                // mqtt:status@v1 1.0.2: keep the last reported indicator mode + receipt time (Eco/Comfort resync input).
                var reportsIndicator = kind == Kind.Status && envelope.IndicatorMode is not null;
                store.Set(envelope.DeviceId, new DeviceRuntimeState(
                    receivedAt,
                    envelope.SoftwareVersion,
                    lastStatusOffline,
                    reportsIndicator ? envelope.IndicatorMode : previous?.IndicatorMode,
                    reportsIndicator ? receivedAt : previous?.IndicatorReportedAtUtc));
            }

            AcceptedCounter.Add(1, new KeyValuePair<string, object?>("kind", kind == Kind.Status ? "status" : "telemetry"));
            var accepted = IngestionResult.Ok(topicDeviceId);

            if (isOffline && !message.Retained)
            {
                var notice = new DeviceOfflineNotice(envelope.DeviceId, device.RoomId, envelope.BootId, receivedAt);
                return (accepted, (sink, ct) => sink.RecordDeviceOfflineAsync(notice, ct));
            }

            if (kind == Kind.Telemetry)
            {
                // Design §2.1 / ARCH-DEC-ITER02-30: Late = timeSynced ∧ receivedAt − deviceTime > staleThreshold, measured on the
                // raw deviceTime (step 7 already replaced a skewed eventTime). Unsynced clocks are meaningless ⇒ ClockSkew only.
                var late = envelope.TimeSynced && receivedAt - envelope.DeviceTime > timers.Value.StaleThreshold;

                // ARCH-DEC-ITER03-7: noise of accepted, non-retained (step 0), not Late telemetry; level value only.
                var noise = envelope.Sound is { } sound && !late
                    ? new NoiseObservation(envelope.DeviceId, device.RoomId, sound.LevelDbA, sound.Calibrated, receivedAt)
                    : null;
                var observation = envelope.Occupancy is { } state
                    ? new OccupancyObservation(envelope.DeviceId, device.RoomId, envelope.BootId, state, eventTime, envelope.DeviceTime, receivedAt, clockSkew, late)
                    : null;
                if (noise is null && observation is null)
                {
                    return (accepted, null);
                }

                return (accepted, async (sink, ct) =>
                {
                    // Noise first: the occupancy push of the same message already carries the new noise (design §3).
                    if (noise is not null)
                    {
                        await sink.RecordNoiseAsync(noise, ct);
                    }

                    if (observation is not null)
                    {
                        await sink.RecordObservationAsync(observation, ct);
                    }
                });
            }

            return (accepted, null);
        }
    }

    /// <summary>Topic filters the adapter subscribes to (never <c>#</c>).</summary>
    public static IReadOnlyList<string> SubscriptionTopics { get; } =
    [
        $"spacepulse/v1/{Organization.MqttOrgId}/devices/+/status",
        $"spacepulse/v1/{Organization.MqttOrgId}/devices/+/telemetry",
        $"spacepulse/v1/{Organization.MqttOrgId}/devices/+/ack",
    ];

    /// <summary>Command topic of one device (mqtt:command@v1 §1).</summary>
    public static string CommandTopic(string deviceId) => $"spacepulse/v1/{Organization.MqttOrgId}/devices/{deviceId}/cmd";

    /// <summary>mqtt:ack@v1 §3 after the registry checks: dedup by messageId (no seq ordering), liveness, event.</summary>
    private (IngestionResult Result, Func<IOccupancyIngestion, CancellationToken, Task>? Work) ProcessAck(
        JsonElement root, Envelope envelope, RegisteredDevice device, DateTimeOffset receivedAt, string topicDeviceId)
    {
        lock (gate)
        {
            if (!tracking.TryGetValue(envelope.DeviceId, out var track))
            {
                track = new DeviceTracking();
                tracking[envelope.DeviceId] = track;
            }

            if (!track.TryRemember(envelope.MessageId, receivedAt))
            {
                return (Reject(RejectReasons.Duplicate, topicDeviceId), null); // QoS 1 redelivery
            }

            // An accepted ack updates the device's last-seen time (liveness); the last status (online/offline) is kept.
            var previous = store.Get(envelope.DeviceId);
            store.Set(
                envelope.DeviceId,
                previous is null
                    ? new DeviceRuntimeState(receivedAt, envelope.SoftwareVersion, LastStatusOffline: false)
                    : previous with { LastSeenUtc = receivedAt, SoftwareVersion = envelope.SoftwareVersion });
        }

        AcceptedCounter.Add(1, new KeyValuePair<string, object?>("kind", "ack"));
        var ack = new IndicatorAckReceived(
            envelope.DeviceId,
            device.RoomId,
            root.GetProperty("commandId").GetGuid(),
            root.GetProperty("attempt").GetInt32(),
            ParseAckResult(root.GetProperty("result").GetString()),
            root.TryGetProperty("reason", out var reason) ? reason.GetString() : null,
            root.TryGetProperty("indicatorMode", out var mode) ? mode.GetString() : null,
            root.TryGetProperty("duplicate", out var duplicate) && duplicate.GetBoolean(),
            receivedAt);
        LogAckAccepted(logger, ack.DeviceId, ack.CommandId, ack.Attempt, ack.Result);
        return (IngestionResult.Ok(topicDeviceId), (_, ct) => events.PublishAsync(ack, ct));
    }

    // Only called after schema validation (enum restricted to these values).
    private static IndicatorAckResult ParseAckResult(string? value) => value switch
    {
        "accepted" => IndicatorAckResult.Accepted,
        "completed" => IndicatorAckResult.Completed,
        "rejected" => IndicatorAckResult.Rejected,
        "failed" => IndicatorAckResult.Failed,
        _ => IndicatorAckResult.Expired,
    };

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
            case "ack":
                kind = Kind.Ack;
                break;
            default:
                return false;
        }

        deviceId = parts[4];
        return true;
    }

    private static OccupancyState? ParseOccupancy(string? value) => value switch
    {
        "occupied" => OccupancyState.Occupied,
        "vacant" => OccupancyState.Vacant,
        "unknown" => OccupancyState.Unknown,
        _ => null,
    };

    private IngestionResult Reject(string reason, string? deviceId)
    {
        Rejected.Add(1, new KeyValuePair<string, object?>("reason", reason));
        if (reason == RejectReasons.Duplicate)
        {
            LogDuplicate(logger, deviceId ?? "-");
        }
        else
        {
            // Reason code + (pattern-validated) deviceId only; never the payload (guidelines §4, SR-OCC-05).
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Indicator ack accepted: deviceId={DeviceId} commandId={CommandId} attempt={Attempt} result={Result}")]
    private static partial void LogAckAccepted(ILogger logger, string deviceId, Guid commandId, int attempt, IndicatorAckResult result);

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
        string? Reason,
        OccupancyState? Occupancy,
        SoundReading? Sound,
        string? IndicatorMode)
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
            root.TryGetProperty("reason", out var reason) ? reason.GetString() : null,
            root.TryGetProperty("occupancy", out var occupancy) && occupancy.TryGetProperty("state", out var occupancyState)
                ? ParseOccupancy(occupancyState.GetString())
                : null,
            root.TryGetProperty("sound", out var sound)
                ? new SoundReading(sound.GetProperty("levelDbA").GetDouble(), sound.GetProperty("calibrated").GetBoolean())
                : null,
            root.TryGetProperty("indicatorMode", out var indicatorMode) ? indicatorMode.GetString() : null);
    }

    /// <summary><c>sound</c> of mqtt:telemetry@v1 (schema-validated: both members required).</summary>
    private sealed record SoundReading(double LevelDbA, bool Calibrated);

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
