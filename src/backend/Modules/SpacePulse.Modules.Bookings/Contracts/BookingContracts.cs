using System.Text.Json.Serialization;

namespace SpacePulse.Modules.Bookings.Contracts;

/// <summary>
/// Booking status (rest-api-v1 §2). ITER-01 persists only <see cref="Confirmed"/> and <see cref="Cancelled"/>;
/// <see cref="Completed"/> is derived on read (feat-002 design §6). Other values are reserved for later stories.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<BookingStatus>))]
public enum BookingStatus
{
    Confirmed,
    CheckedIn,
    Cancelled,
    AutoReleased,
    ReleasedEarly,
    Completed,
}

/// <summary>B1 body. Only these properties are bound (SR-BKG-01); times are UTC strings ending in <c>Z</c>, parsed strictly.</summary>
public sealed record CreateBookingRequest(string? RoomId, string? StartUtc, string? EndUtc, int? Attendees, string? Title);

/// <summary>B4 body (<c>{}</c> or <c>{ "reason": "…" }</c>, reason ≤ 200 characters).</summary>
public sealed record CancelBookingRequest(string? Reason);

/// <summary><c>checkInWindow</c> of a <see cref="BookingDto"/> (domain-model glossary, BR-011).</summary>
public sealed record CheckInWindowDto(DateTimeOffset OpensAtUtc, DateTimeOffset GraceExpiresAtUtc);

/// <summary>
/// <c>Booking</c> resource (rest-api-v1 §2, ITER-01-A1). <c>checkIn</c>, <c>ghost</c> and <c>releaseRewardEligible</c>
/// are always <c>null</c> in ITER-01 (typed when US-011/US-012 deliver them); <c>flags</c> is empty.
/// </summary>
public sealed record BookingDto(
    Guid BookingId,
    string RoomId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    DateTimeOffset EffectiveEndUtc,
    int Attendees,
    string? Title,
    BookingStatus Status,
    IReadOnlyList<string> Flags,
    object? CheckIn,
    object? Ghost,
    CheckInWindowDto CheckInWindow,
    bool? ReleaseRewardEligible,
    string? CancelReason,
    DateTimeOffset CreatedAtUtc);

/// <summary>
/// R3 <c>ScheduleItem</c> as seen by the booker or a FacilityManager (BR-009). Callers without that right receive a
/// separate, smaller type that has no <c>bookingId</c>/<c>title</c>/<c>bookerDisplayName</c> at all (SR-BKG-06).
/// </summary>
public sealed record ScheduleItemDto(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? BookingId,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    BookingStatus Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BookerDisplayName,
    bool IsOwn);
