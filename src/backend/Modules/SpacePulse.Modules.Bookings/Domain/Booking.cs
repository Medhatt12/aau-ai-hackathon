using SpacePulse.Modules.Bookings.Contracts;

namespace SpacePulse.Modules.Bookings.Domain;

/// <summary>
/// Booking aggregate (domain-model v2, design §4.1). Persisted statuses: <c>Confirmed</c>, <c>CheckedIn</c>, <c>Cancelled</c>,
/// <c>AutoReleased</c>. "Unconfirmed" is not a status: <c>Confirmed</c> + <c>GhostClassification = Unverified</c>.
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

    /// <summary>Persisted at create = <c>max(start − lead, createdAt)</c> (ARCH-DEC-ITER02-6): timers changes never move it.</summary>
    public DateTimeOffset CheckInOpensAtUtc { get; set; }

    /// <summary>Persisted at create = <c>max(start, createdAt) + grace</c> (ARCH-DEC-ITER02-6); evaluator candidate index.</summary>
    public DateTimeOffset GraceExpiresAtUtc { get; set; }

    /// <summary>Manual: request time; Presence: backend receipt time of the Occupied message (BR-011).</summary>
    public DateTimeOffset? CheckedInAtUtc { get; set; }

    public CheckInMethod? CheckInMethod { get; set; }

    /// <summary><c>Verified</c> (auto-released) or <c>Unverified</c> (Unconfirmed flag); set exactly once by the evaluator.</summary>
    public GhostClassification? GhostClassification { get; set; }

    public DateTimeOffset? GhostEvaluatedAtUtc { get; set; }

    /// <summary>Known coverage of the window (0…1) at evaluation — audit/test only.</summary>
    public double? GhostCoverage { get; set; }

    /// <summary>Comma list of Unverified reasons (codes only, never on the wire) — audit/test only.</summary>
    public string? GhostReasons { get; set; }

    /// <summary>Auto-release (and, with US-013, early release) time.</summary>
    public DateTimeOffset? ReleasedAtUtc { get; set; }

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
