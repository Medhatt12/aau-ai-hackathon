using Microsoft.AspNetCore.Http;
using SpacePulse.BuildingBlocks.Http;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>An expected failure of a booking use case (one problem per response, feat-002 design §4).</summary>
internal sealed record BookingError(int Status, string Code, string Detail, IReadOnlyDictionary<string, string[]>? Errors = null);

/// <summary>Result of a booking use case: either a value or a <see cref="BookingError"/> (expected failures are never thrown).</summary>
internal readonly record struct Outcome<T>(T? Value, BookingError? Error)
{
    public bool IsSuccess => Error is null;

    public static implicit operator Outcome<T>(T value) => new(value, null);

    public static implicit operator Outcome<T>(BookingError error) => new(default, error);
}

/// <summary>
/// <c>booking.*</c> codes and exact <c>detail</c> texts (rest-api-v1 §3, feat-002 design §4; en dash = U+2013).
/// Texts never contain other users' data or submitted values (SR-BKG-07).
/// </summary>
internal static class BookingProblems
{
    public const string Misaligned = "booking.misaligned";
    public const string DurationOutOfRange = "booking.duration-out-of-range";
    public const string StartInPast = "booking.start-in-past";
    public const string OutsideHorizon = "booking.outside-horizon";
    public const string OutsideBookableHours = "booking.outside-bookable-hours";
    public const string CapacityExceeded = "booking.capacity-exceeded";
    public const string CancelReasonRequired = "booking.cancel-reason-required";
    public const string RoomConflict = "booking.room-conflict";
    public const string UserOverlap = "booking.user-overlap";
    public const string LimitReached = "booking.limit-reached";
    public const string InvalidState = "booking.invalid-state";

    public const string InvalidRequestDetail = "The request is invalid";
    public const string EndBeforeStartDetail = "End time must be after start time";

    public static BookingError Validation(IReadOnlyDictionary<string, string[]> errors) =>
        new(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, InvalidRequestDetail, errors);

    public static BookingError EndNotAfterStart() =>
        new(StatusCodes.Status400BadRequest, ProblemCodes.ValidationFailed, EndBeforeStartDetail,
            new Dictionary<string, string[]> { ["endUtc"] = [EndBeforeStartDetail] });

    public static BookingError MisalignedTimes() =>
        new(StatusCodes.Status400BadRequest, Misaligned, "Start and end must be on 15-minute boundaries");

    public static BookingError DurationOutOfRangeError() =>
        new(StatusCodes.Status400BadRequest, DurationOutOfRange, "Duration must be between 15 minutes and 4 hours");

    public static BookingError StartInPastError() =>
        new(StatusCodes.Status400BadRequest, StartInPast, "Bookings cannot start before the current 15-minute slot");

    public static BookingError OutsideHorizonError() =>
        new(StatusCodes.Status400BadRequest, OutsideHorizon, "Bookings are possible up to 14 days ahead");

    public static BookingError OutsideBookableHoursError(TimeOnly from, TimeOnly to) =>
        new(StatusCodes.Status400BadRequest, OutsideBookableHours,
            $"Bookable hours are {from.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}\u2013{to.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}");

    public static BookingError RoomNotFound() =>
        new(StatusCodes.Status404NotFound, ProblemCodes.ResourceNotFound, "Room not found");

    public static BookingError BookingNotFound() =>
        new(StatusCodes.Status404NotFound, ProblemCodes.ResourceNotFound, "Booking not found");

    public static BookingError CapacityExceededError(int capacity) =>
        new(StatusCodes.Status400BadRequest, CapacityExceeded, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Room capacity is {capacity}"));

    public static BookingError RoomConflictError() =>
        new(StatusCodes.Status409Conflict, RoomConflict, "Room already booked");

    public static BookingError UserOverlapError() =>
        new(StatusCodes.Status409Conflict, UserOverlap, "You already have a booking at this time");

    public static BookingError LimitReachedError() =>
        new(StatusCodes.Status409Conflict, LimitReached, "You can have at most 5 upcoming bookings");

    public static BookingError Forbidden() =>
        new(StatusCodes.Status403Forbidden, ProblemCodes.AuthForbidden, ProblemCodes.DefaultDetail(ProblemCodes.AuthForbidden));

    public static BookingError CancelReasonRequiredError() =>
        new(StatusCodes.Status400BadRequest, CancelReasonRequired, "A reason is required to cancel another user's booking");

    public static BookingError AlreadyCancelled() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking is already cancelled");

    public static BookingError AlreadyStarted() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking has already started");

    public static BookingError NoLongerCancellable() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking can no longer be cancelled");

    // B5 (design §4.5, rest-api-v1 §3 ITER-02-A1). {HH:mm} = org-local time (24 h).
    public const string CheckInNotOpen = "booking.check-in-not-open";
    public const string CheckInClosed = "booking.check-in-closed";

    public static BookingError CheckInNotOpenError(string localOpens) =>
        new(StatusCodes.Status409Conflict, CheckInNotOpen, $"Check-in opens at {localOpens}");

    public static BookingError CheckInClosedError(string localGraceExpiry) =>
        new(StatusCodes.Status409Conflict, CheckInClosed, $"Check-in closed at {localGraceExpiry}");

    public static BookingError WasReleased() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking was released");

    public static BookingError WasCancelled() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking was cancelled");

    public static BookingError NoLongerCheckInable() =>
        new(StatusCodes.Status409Conflict, InvalidState, "Booking can no longer be checked in");
}
