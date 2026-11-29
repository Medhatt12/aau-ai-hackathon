using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Energy.Contracts;

namespace SpacePulse.Host.Realtime;

/// <summary>
/// <c>RoomStatus</c> (rest-api-v1 §2 R4 item = <c>signalr:room-status@v1</c> payload without <c>contractVersion</c>/<c>pushedAtUtc</c>).
/// Optional members are always emitted as <c>null</c>. No booking id, user, title or name (BR-009, SR-RT-04).
/// Enum values are carried as their PascalCase names (wire contract), independent of module enum serialisation.
/// </summary>
public sealed record RoomStatusDto(
    string RoomId,
    string Name,
    int Capacity,
    long Sequence,
    RoomStatusBookingDto Booking,
    RoomStatusOccupancyDto Occupancy,
    RoomStatusNoiseDto Noise,
    RoomEnergyDto? Energy);

/// <summary><c>RoomStatus.booking</c> (design §4.6/§6.3).</summary>
public sealed record RoomStatusBookingDto(string Now, DateTimeOffset? CurrentUntilUtc, DateTimeOffset? NextStartUtc, bool Unconfirmed);

/// <summary><c>RoomStatus.occupancy</c> (design §3/§6.3).</summary>
public sealed record RoomStatusOccupancyDto(string State, string? UnknownReason, string? EvidenceClass, DateTimeOffset? LastUpdatedUtc, DateTimeOffset? ReceivedAtUtc);

/// <summary>
/// <c>RoomStatus.noise</c> (v1.1, US-034, signalr-room-status-v1 §2.1): always present; <c>levelDbA</c>/<c>calibrated</c>
/// null when <c>level</c> is <c>Unknown</c>; <c>receivedAtUtc</c> null if no value was ever received.
/// </summary>
public sealed record RoomStatusNoiseDto(string Level, double? LevelDbA, bool? Calibrated, DateTimeOffset? ReceivedAtUtc);

/// <summary>R4 <c>RoomStatusSnapshot</c>.</summary>
public sealed record RoomStatusSnapshotDto(DateTimeOffset GeneratedAtUtc, IReadOnlyList<RoomStatusDto> Rooms);

/// <summary>Hub message <c>RoomStatusChanged</c> (contract §2): <c>RoomStatus</c> + <c>contractVersion</c> + <c>pushedAtUtc</c>.</summary>
public sealed record RoomStatusChangedMessage(
    int ContractVersion,
    DateTimeOffset PushedAtUtc,
    string RoomId,
    string Name,
    int Capacity,
    long Sequence,
    RoomStatusBookingDto Booking,
    RoomStatusOccupancyDto Occupancy,
    RoomStatusNoiseDto Noise,
    RoomEnergyDto? Energy)
{
    public static RoomStatusChangedMessage From(RoomStatusDto status, DateTimeOffset pushedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(status);
        return new(RealtimeContract.Version, pushedAtUtc, status.RoomId, status.Name, status.Capacity, status.Sequence, status.Booking, status.Occupancy, status.Noise, status.Energy);
    }
}

/// <summary>Hub message <c>MyBookingChanged</c> (contract §2), sent only to the booker's group.</summary>
public sealed record MyBookingChangedMessage(int ContractVersion, BookingDto Booking, BookingChangeReason Reason, DateTimeOffset PushedAtUtc);

/// <summary>Names fixed by <c>signalr:room-status@v1</c>.</summary>
public static class RealtimeContract
{
    public const int Version = 1;
    public const string HubPath = "/hubs/v1/room-status";
    public const string HubPathPrefix = "/hubs";
    public const string BoardGroup = "board";
    public const string RoomStatusChanged = "RoomStatusChanged";
    public const string MyBookingChanged = "MyBookingChanged";

    public static string UserGroup(Guid userId) => "user:" + userId.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
}
