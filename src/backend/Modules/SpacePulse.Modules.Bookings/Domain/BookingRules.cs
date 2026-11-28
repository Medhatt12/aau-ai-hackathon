using SpacePulse.Modules.Bookings.Contracts;

namespace SpacePulse.Modules.Bookings.Domain;

/// <summary>Organization calendar used by BR-005 (time zone + bookable local hours).</summary>
internal sealed record BookingCalendar(TimeZoneInfo Zone, TimeOnly BookableFrom, TimeOnly BookableTo);

/// <summary>Slot rule violations in evaluation order (feat-002 design §4 steps 2–6).</summary>
internal enum SlotRuleViolation
{
    Misaligned,
    DurationOutOfRange,
    StartInPast,
    OutsideHorizon,
    OutsideBookableHours,
}

/// <summary>Pure booking rules BR-003…BR-007 (no I/O, no clock: <c>now</c> is always passed in).</summary>
internal static class BookingRules
{
    public const long SlotMilliseconds = 900_000;
    public const int MaxActiveBookingsPerUser = 5;
    public const int HorizonDays = 14;
    public const int TitleMaxLength = 100;
    public const int CancelReasonMaxLength = 200;

    /// <summary>Wire flag of an Unverified ghost evaluation (rest-api-v1 §2, V-16).</summary>
    public const string UnconfirmedSensorUnknownFlag = "UnconfirmedSensorUnknown";

    public static readonly TimeSpan SlotLength = TimeSpan.FromMilliseconds(SlotMilliseconds);
    public static readonly TimeSpan MinDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromHours(4);

    /// <summary>BR-003: on a 15-minute boundary (implies seconds = milliseconds = 0). UTC alignment equals local alignment.</summary>
    public static bool IsAligned(DateTimeOffset instant) => instant.ToUnixTimeMilliseconds() % SlotMilliseconds == 0;

    /// <summary>BR-005: start of the 15-minute slot that contains <paramref name="now"/> (floor, UTC).</summary>
    public static DateTimeOffset CurrentSlotStart(DateTimeOffset now)
    {
        var ms = now.ToUnixTimeMilliseconds();
        var floored = ms - (((ms % SlotMilliseconds) + SlotMilliseconds) % SlotMilliseconds);
        return DateTimeOffset.FromUnixTimeMilliseconds(floored);
    }

    /// <summary>Steps 2–6 of the B1/R2 validation order; <c>null</c> when the slot is acceptable. Requires <c>end &gt; start</c>.</summary>
    public static SlotRuleViolation? CheckSlot(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now, BookingCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        if (!IsAligned(start) || !IsAligned(end))
        {
            return SlotRuleViolation.Misaligned;
        }

        var duration = end - start;
        if (duration < MinDuration || duration > MaxDuration)
        {
            return SlotRuleViolation.DurationOutOfRange;
        }

        if (start < CurrentSlotStart(now))
        {
            return SlotRuleViolation.StartInPast;
        }

        var localStart = TimeZoneInfo.ConvertTime(start, calendar.Zone);
        var localEnd = TimeZoneInfo.ConvertTime(end, calendar.Zone);
        var localToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, calendar.Zone).DateTime);
        if (DateOnly.FromDateTime(localStart.DateTime) > localToday.AddDays(HorizonDays))
        {
            return SlotRuleViolation.OutsideHorizon;
        }

        // Same local day (an end at 00:00 of the next day is a different day) and within bookable local hours.
        if (localEnd.Date != localStart.Date
            || TimeOnly.FromDateTime(localStart.DateTime) < calendar.BookableFrom
            || TimeOnly.FromDateTime(localEnd.DateTime) > calendar.BookableTo)
        {
            return SlotRuleViolation.OutsideBookableHours;
        }

        return null;
    }

    /// <summary>Slot starts <c>start + k·15 min</c> for <c>k = 0 … (end − start)/15 min − 1</c> (aligned input).</summary>
    public static IReadOnlyList<DateTimeOffset> Slots(DateTimeOffset start, DateTimeOffset end)
    {
        var slots = new List<DateTimeOffset>();
        for (var slot = start; slot < end; slot += SlotLength)
        {
            slots.Add(slot);
        }

        return slots;
    }

    /// <summary>Design §6: an active booking whose end has passed is reported as <c>Completed</c> (idempotent with a persisted value).</summary>
    public static BookingStatus DeriveStatus(BookingStatus persisted, DateTimeOffset endUtc, DateTimeOffset now) =>
        persisted is BookingStatus.Confirmed or BookingStatus.CheckedIn && endUtc <= now ? BookingStatus.Completed : persisted;

    /// <summary>
    /// Design §4.1: <c>min(ReleasedAtUtc, EndUtc)</c> for released bookings, the cancel time for cancelled ones, else <c>EndUtc</c>.
    /// </summary>
    public static DateTimeOffset EffectiveEnd(Booking booking)
    {
        ArgumentNullException.ThrowIfNull(booking);
        return booking.Status switch
        {
            BookingStatus.Cancelled when booking.CancelledAtUtc is { } cancelledAt => cancelledAt,
            BookingStatus.AutoReleased or BookingStatus.ReleasedEarly when booking.ReleasedAtUtc is { } releasedAt =>
                releasedAt < booking.EndUtc ? releasedAt : booking.EndUtc,
            _ => booking.EndUtc,
        };
    }

    /// <summary>
    /// Glossary (BR-011): window <c>[max(start − lead, createdAt), graceExpiry]</c>, grace expiry = <c>max(start, createdAt) + grace</c>.
    /// </summary>
    public static (DateTimeOffset OpensAt, DateTimeOffset GraceExpiresAt) CheckInWindow(
        DateTimeOffset start, DateTimeOffset createdAt, TimeSpan lead, TimeSpan grace)
    {
        var opens = start - lead > createdAt ? start - lead : createdAt;
        var graceExpires = (start > createdAt ? start : createdAt) + grace;
        return (opens, graceExpires);
    }
}
