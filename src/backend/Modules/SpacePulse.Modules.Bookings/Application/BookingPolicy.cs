using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>The authenticated caller of a booking use case (object-level checks live in the use cases, SEC-REQ-07).</summary>
internal readonly record struct BookingCaller(Guid UserId, string Role)
{
    public bool IsFacilityManager => string.Equals(Role, Roles.FacilityManager, StringComparison.Ordinal);

    public bool MaySeeDetailsOf(Booking booking) => booking.UserId == UserId || IsFacilityManager;
}

/// <summary>A slot that passed steps 1–6 of the validation order.</summary>
internal readonly record struct ValidatedSlot(DateTimeOffset Start, DateTimeOffset End, int Attendees);

/// <summary>Shared rule evaluation and mapping for the booking use cases.</summary>
internal sealed class BookingPolicy(BookingCalendar calendar, IOptions<BookingTimerOptions> timers)
{
    public BookingCalendar Calendar => calendar;

    /// <summary>
    /// Steps 1b–6 of feat-002 design §4 (step 1 field errors must already be empty).
    /// </summary>
    public BookingError? CheckSlot(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        if (end <= start)
        {
            return BookingProblems.EndNotAfterStart();
        }

        return BookingRules.CheckSlot(start, end, now, calendar) switch
        {
            null => null,
            SlotRuleViolation.Misaligned => BookingProblems.MisalignedTimes(),
            SlotRuleViolation.DurationOutOfRange => BookingProblems.DurationOutOfRangeError(),
            SlotRuleViolation.StartInPast => BookingProblems.StartInPastError(),
            SlotRuleViolation.OutsideHorizon => BookingProblems.OutsideHorizonError(),
            _ => BookingProblems.OutsideBookableHoursError(calendar.BookableFrom, calendar.BookableTo),
        };
    }

    /// <summary>BR-011 window persisted at create (ARCH-DEC-ITER02-6) from the current timers.</summary>
    public (DateTimeOffset OpensAt, DateTimeOffset GraceExpiresAt) CheckInWindowFor(DateTimeOffset start, DateTimeOffset createdAt) =>
        BookingRules.CheckInWindow(
            start,
            createdAt,
            TimeSpan.FromSeconds(timers.Value.CheckInLeadSeconds),
            TimeSpan.FromSeconds(timers.Value.GracePeriodSeconds));

    /// <summary>
    /// Wire mapping (rest-api-v1 §2, ITER-02-A1): <c>checkInWindow</c> from the persisted columns; <c>flags</c> =
    /// <c>["UnconfirmedSensorUnknown"]</c> iff the ghost evaluation was Unverified (any status, incl. derived Completed).
    /// </summary>
    public static BookingDto Map(Booking booking, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(booking);
        var unverified = booking.GhostClassification == GhostClassification.Unverified;
        return new BookingDto(
            booking.Id,
            booking.RoomId,
            booking.StartUtc,
            booking.EndUtc,
            BookingRules.EffectiveEnd(booking),
            booking.Attendees,
            booking.Title,
            BookingRules.DeriveStatus(booking.Status, booking.EndUtc, now),
            unverified ? [BookingRules.UnconfirmedSensorUnknownFlag] : [],
            booking.CheckedInAtUtc is { } at && booking.CheckInMethod is { } method ? new CheckInDto(at, method) : null,
            booking.GhostClassification is { } classification && booking.GhostEvaluatedAtUtc is { } evaluatedAt
                ? new GhostDto(classification, evaluatedAt)
                : null,
            new CheckInWindowDto(booking.CheckInOpensAtUtc, booking.GraceExpiresAtUtc),
            ReleaseRewardEligible: null,
            booking.CancelReason,
            booking.CreatedAtUtc);
    }
}
