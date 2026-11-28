using SpacePulse.Modules.Bookings.Contracts;

namespace SpacePulse.Modules.Bookings.Domain;

/// <summary>
/// Booking aggregate (domain-model v2). Persisted statuses in ITER-01: <c>Confirmed</c>, <c>Cancelled</c>.
/// Invariant I8: slot claims exist iff the booking is active (<c>Confirmed</c>/<c>CheckedIn</c>) in the database.
/// </summary>
internal sealed class Booking
{
    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public string RoomId { get; set; } = string.Empty;

    public Guid UserId { get; set; }

    /// <summary>Trimmed, ≤ 100 characters, <c>null</c> when empty. Personal data: never logged.</summary>
    public string? Title { get; set; }

    public int Attendees { get; set; }

    public DateTimeOffset StartUtc { get; set; }

    public DateTimeOffset EndUtc { get; set; }

    public BookingStatus Status { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }

    public DateTimeOffset? CancelledAtUtc { get; set; }

    public Guid? CancelledByUserId { get; set; }

    /// <summary>Audit (SR-BKG-17): role of the cancelling actor at the time of the cancel.</summary>
    public string? CancelledByRole { get; set; }

    /// <summary>Trimmed, ≤ 200 characters. Visible to booker and FacilityManager only; never logged.</summary>
    public string? CancelReason { get; set; }

    public bool IsActiveInDatabase => Status is BookingStatus.Confirmed or BookingStatus.CheckedIn;
}

/// <summary>One 15-min slot of a room held by an active booking. PK (RoomId, SlotStartUtc) = the BR-006 guarantee.</summary>
internal sealed class RoomSlotClaim
{
    public string RoomId { get; set; } = string.Empty;

    public DateTimeOffset SlotStartUtc { get; set; }

    public Guid BookingId { get; set; }
}

/// <summary>One 15-min slot of a user held by an active booking. PK (UserId, SlotStartUtc) = the BR-007 overlap guarantee.</summary>
internal sealed class UserSlotClaim
{
    public Guid UserId { get; set; }

    public DateTimeOffset SlotStartUtc { get; set; }

    public Guid BookingId { get; set; }
}
