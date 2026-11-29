namespace SpacePulse.Modules.DeviceIntegration.Contracts;

// FEAT-007 (feat-007-008 design §2, ARCH-DEC-ITER04-1/-12): DeviceIntegration is transport only — it publishes
// mqtt:command@v1, ingests mqtt:ack@v1 and exposes status.indicatorMode. The command lifecycle lives in Energy.

/// <summary>Indicator mode (wire: <c>eco</c> | <c>comfort</c>).</summary>
public enum IndicatorMode
{
    Eco,
    Comfort,
}

/// <summary>Why a command was sent (wire: <c>rule</c> | <c>resync</c>; <c>manual</c> is reserved and never sent).</summary>
public enum IndicatorCommandTrigger
{
    Rule,
    Resync,
}

/// <summary><c>result</c> of an mqtt:ack@v1 message.</summary>
public enum IndicatorAckResult
{
    Accepted,
    Completed,
    Rejected,
    Failed,
    Expired,
}

/// <summary>
/// One active registry device that can show the room's Eco/Comfort indicator (design §2).
/// <paramref name="Connection"/> uses the D1 rule (<see cref="DeviceConnection"/>); <paramref name="ReportedIndicatorMode"/> is the
/// last accepted <c>status.indicatorMode</c> (<c>eco</c> | <c>comfort</c> | <c>unknown</c> | null) received at <paramref name="ReportedAtUtc"/>.
/// </summary>
public sealed record IndicatorDeviceDto(
    string RoomId,
    string DeviceId,
    string EvidenceClass,
    string Connection,
    string? ReportedIndicatorMode,
    DateTimeOffset? ReportedAtUtc);

/// <summary>Active registry devices with indicator state (rooms without an active device — Atlas — are absent).</summary>
public interface IIndicatorDevices
{
    /// <summary>Active devices sorted by roomId, then deviceId.</summary>
    IReadOnlyList<IndicatorDeviceDto> List();

    /// <summary>The room's active device (first by deviceId), or <c>null</c>.</summary>
    IndicatorDeviceDto? FindByRoom(string roomId);
}

/// <summary>
/// One attempt of a <c>setIndicatorMode</c> command (mqtt:command@v1 §3). <paramref name="CommandId"/>,
/// <paramref name="IssuedAtUtc"/> and <paramref name="ExpiresAtUtc"/> are identical for every attempt of one command.
/// </summary>
public sealed record IndicatorCommand(
    Guid CommandId,
    string RoomId,
    string DeviceId,
    IndicatorMode Mode,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    int Attempt,
    IndicatorCommandTrigger Trigger);

public enum IndicatorPublishOutcome
{
    Published,
    BrokerUnavailable,
    Invalid,
}

/// <summary>
/// Publishes one command attempt (QoS 1, retain false) to the room's active registry device after schema validation (BR-025).
/// Never call from an MQTT receive callback (design §2, ARCH-DEC-ITER04-3); only the Energy engine calls it.
/// </summary>
public interface IIndicatorCommandPublisher
{
    Task<IndicatorPublishOutcome> PublishAsync(IndicatorCommand command, CancellationToken ct);
}

/// <summary>
/// Integration event: an accepted mqtt:ack@v1 message (ingress rules §3 passed). <paramref name="IndicatorMode"/> is the
/// wire value (<c>eco</c> | <c>comfort</c> | <c>unknown</c> | null); <paramref name="ReceivedAtUtc"/> is the backend receipt time.
/// </summary>
public sealed record IndicatorAckReceived(
    string DeviceId,
    string RoomId,
    Guid CommandId,
    int Attempt,
    IndicatorAckResult Result,
    string? Reason,
    string? IndicatorMode,
    bool Duplicate,
    DateTimeOffset ReceivedAtUtc);
