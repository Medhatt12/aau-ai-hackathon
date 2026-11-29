using System.Text.Json.Serialization;

namespace SpacePulse.Modules.Energy.Contracts;

/// <summary>
/// <c>RoomStatus.energy</c> / <c>RoomEnergy</c> (rest-api-v1 v1.2, signalr-room-status-v1 v1.2, feat-007-008 design §7.1).
/// Mode/state are those of the room's <b>latest</b> mode command (never <c>Superseded</c>). <paramref name="RoomId"/> is not on the wire.
/// </summary>
public sealed record RoomEnergyDto(
    [property: JsonIgnore] string RoomId,
    string Mode,
    string State,
    string? UnconfirmedReason,
    string Reason,
    DateTimeOffset? NextBookingStartUtc,
    DateTimeOffset DecidedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    string EvidenceClass);

/// <summary>In-memory snapshot of the Energy engine; <c>null</c> for rooms without indicator device or before the first decision.</summary>
public interface IRoomEnergyQueries
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Binding name fixed by feat-007-008 design §2; C#-only consumers.")]
    RoomEnergyDto? Get(string roomId);
}

/// <summary>Integration event (Energy → Host/Realtime): the room's <c>energy</c> changed (decision, state, reason, next booking).</summary>
public sealed record RoomModeChanged(string RoomId);

/// <summary>E2 <c>EcoTimers</c> (seconds); <paramref name="Overrides"/> = names differing from the defaults 600 / 300 / 900.</summary>
public sealed record EcoTimersDto(int EcoVacantDelaySeconds, int EcoMinIntervalSeconds, int EcoLookaheadSeconds, IReadOnlyList<string> Overrides);

/// <summary><c>SustainabilityToday.roomHoursRecovered</c> (M-01).</summary>
public sealed record RoomHoursRecoveredDto(double Hours, int ReleasedBookings, int AutoReleased, int ReleasedEarly);

/// <summary>One device-fed room of <c>SustainabilityToday.rooms</c> (unrounded values).</summary>
public sealed record SustainabilityRoomDto(
    string RoomId,
    string Name,
    double PowerDeltaKw,
    double EcoHours,
    double EstimatedKwh,
    string EvidenceClass,
    RoomEnergyDto? Energy);

/// <summary>
/// E1 <c>SustainabilityToday</c> (FacilityManager only). All numbers unrounded; only confirmed Eco time counts (BR-026 v2).
/// No booking id, user, title or user name (BR-009).
/// </summary>
public sealed record SustainabilityTodayDto(
    DateTimeOffset AsOfUtc,
    DateTimeOffset PeriodStartUtc,
    string TimeZone,
    double EcoHours,
    double EstimatedKwh,
    double EstimatedCo2eKg,
    double PowerDeltaKw,
    double EmissionFactorKgPerKwh,
    IReadOnlyList<string> EvidenceClasses,
    RoomHoursRecoveredDto RoomHoursRecovered,
    IReadOnlyList<SustainabilityRoomDto> Rooms,
    EcoTimersDto EcoTimers);
