using System.Text.Json.Serialization;

namespace SpacePulse.Modules.Bookings.Contracts;

/// <summary>
/// Booking status (rest-api-v1 §2). Persisted: <see cref="Confirmed"/>, <see cref="CheckedIn"/>, <see cref="Cancelled"/>,
/// <see cref="AutoReleased"/> (ITER-02); <see cref="Completed"/> is derived on read; <see cref="ReleasedEarly"/> is reserved (US-013).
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
/// <c>Booking</c> resource (rest-api-v1 §2, ITER-02-A1). <c>checkIn</c>/<c>ghost</c> are emitted as <c>null</c> when absent;
/// <c>flags</c> contains <c>UnconfirmedSensorUnknown</c> iff <c>ghost.classification = Unverified</c>;
/// <c>releaseRewardEligible</c> stays <c>null</c> until US-013.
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
    CheckInDto? CheckIn,
    GhostDto? Ghost,
    CheckInWindowDto CheckInWindow,
    bool? ReleaseRewardEligible,
    string? CancelReason,
    DateTimeOffset CreatedAtUtc);

/// <summary>Board booking status of a room "now" (V-13, design §4.6). Rooms without a current booking are <see cref="Free"/>.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardBookingNow>))]
public enum BoardBookingNow
{
    Free,
    Booked,
    CheckedIn,
}

/// <summary>Room-level booking state for the board — no booking id, user or title (BR-009, SR-BKG-08).</summary>
public sealed record RoomBookingNowDto(string RoomId, BoardBookingNow Now, DateTimeOffset? CurrentUntilUtc, DateTimeOffset? NextStartUtc, bool Unconfirmed);

/// <summary>Board read rule (design §4.6), owned by Bookings, consumed by Host/Realtime.</summary>
public interface IBookingBoardQueries
{
    /// <summary>Rooms without a current or later-today booking are absent (= <see cref="BoardBookingNow.Free"/>).</summary>
    Task<IReadOnlyDictionary<string, RoomBookingNowDto>> GetNowAsync(DateTimeOffset now, CancellationToken ct);
}

/// <summary><c>checkIn</c> of a <see cref="BookingDto"/> (replaces <c>object?</c>, ARCH-DEC-ITER01-13).</summary>
public sealed record CheckInDto(DateTimeOffset AtUtc, CheckInMethod Method);

[JsonConverter(typeof(JsonStringEnumConverter<CheckInMethod>))]
public enum CheckInMethod
{
    Manual,
    Presence,
}

/// <summary><c>ghost</c> of a <see cref="BookingDto"/>: classification at grace expiry.</summary>
public sealed record GhostDto(GhostClassification Classification, DateTimeOffset EvaluatedAtUtc);

[JsonConverter(typeof(JsonStringEnumConverter<GhostClassification>))]
public enum GhostClassification
{
    Verified,
    Unverified,

    /// <summary>Reserved (FEAT-006); never set in ITER-02.</summary>
    Overturned,
}

/// <summary>S1 <c>Timers</c> (rest-api-v1 §2); <paramref name="Overrides"/> = names of values that differ from their defaults.</summary>
public sealed record TimersDto(string TimeZone, int CheckInLeadSeconds, int GracePeriodSeconds, int StaleThresholdSeconds, IReadOnlyList<string> Overrides);

[JsonConverter(typeof(JsonStringEnumConverter<BookingChangeReason>))]
public enum BookingChangeReason
{
    Created,
    Cancelled,
    CheckedIn,
    AutoReleased,
    Unconfirmed,

    /// <summary>Reserved for US-013 (stretch).</summary>
    ReleasedEarly,
}

/// <summary>
/// Integration event (design §1.2): published only after commit and only by the writer whose conditional update affected
/// one row. <paramref name="UserId"/> is the booker (also when a FacilityManager acted).
/// </summary>
public sealed record BookingChanged(Guid BookingId, string RoomId, Guid UserId, BookingChangeReason Reason, BookingDto Booking, DateTimeOffset OccurredAtUtc);

/// <summary>
/// A released booking for room-hours recovered (M-01, feat-007-008 design §6, ARCH-DEC-ITER04-11). Room-level facts only —
/// no booking id, user or title (BR-009). <paramref name="Status"/> is <see cref="BookingStatus.AutoReleased"/> or
/// <see cref="BookingStatus.ReleasedEarly"/>.
/// </summary>
public sealed record ReleasedBookingDto(string RoomId, BookingStatus Status, DateTimeOffset EndUtc, DateTimeOffset ReleasedAtUtc);

/// <summary>Read-only release query owned by Bookings, consumed by Energy (E1).</summary>
public interface IBookingReleaseQueries
{
    /// <summary>Status ∈ {AutoReleased, ReleasedEarly} ∧ <paramref name="fromUtc"/> ≤ ReleasedAtUtc &lt; <paramref name="toUtc"/>.</summary>
    Task<IReadOnlyList<ReleasedBookingDto>> GetReleasedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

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
