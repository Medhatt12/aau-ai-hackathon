using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.TestCalendar;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>Pure domain rules BR-003…BR-005 and design §3/§6 (no I/O; clock passed in).</summary>
public sealed class BookingRulesTests
{
    // Tuesday 2026-12-01 09:00 Europe/Vienna.
    private static readonly DateTimeOffset Now = Local(2026, 12, 1, 9);

    [Theory]
    [InlineData(0, true)]
    [InlineData(15, true)]
    [InlineData(10, false)]
    public void Alignment_is_on_fifteen_minute_boundaries(int minute, bool aligned) =>
        Assert.Equal(aligned, BookingRules.IsAligned(Local(2026, 12, 2, 10, minute)));

    [Fact]
    public void Seconds_or_milliseconds_break_alignment()
    {
        Assert.False(BookingRules.IsAligned(Local(2026, 12, 2, 10).AddSeconds(1)));
        Assert.False(BookingRules.IsAligned(Local(2026, 12, 2, 10).AddMilliseconds(1)));
    }

    [Fact]
    public void Current_slot_start_is_the_floor_to_fifteen_minutes()
    {
        Assert.Equal(Local(2026, 12, 2, 13, 15), BookingRules.CurrentSlotStart(Local(2026, 12, 2, 13, 20)));
        Assert.Equal(Local(2026, 12, 2, 13, 15), BookingRules.CurrentSlotStart(Local(2026, 12, 2, 13, 15)));
        Assert.Equal(Local(2026, 12, 2, 13, 15), BookingRules.CurrentSlotStart(Local(2026, 12, 2, 13, 29).AddSeconds(59)));
    }

    public static TheoryData<DateTimeOffset, DateTimeOffset, string?> Slots() => new()
    {
        { Local(2026, 12, 2, 10), Local(2026, 12, 2, 11), null },
        { Local(2026, 12, 2, 10, 10), Local(2026, 12, 2, 11), nameof(SlotRuleViolation.Misaligned) },
        { Local(2026, 12, 2, 10), Local(2026, 12, 2, 14, 15), nameof(SlotRuleViolation.DurationOutOfRange) },
        { Local(2026, 12, 2, 10), Local(2026, 12, 2, 14), null },
        { Local(2026, 12, 2, 10), Local(2026, 12, 2, 10, 15), null },
        { Local(2026, 12, 1, 8, 45), Local(2026, 12, 1, 9, 45), nameof(SlotRuleViolation.StartInPast) },
        { Local(2026, 12, 1, 9), Local(2026, 12, 1, 10), null },
        { Local(2026, 12, 15, 21), Local(2026, 12, 15, 22), null },
        { Local(2026, 12, 16, 7), Local(2026, 12, 16, 8), nameof(SlotRuleViolation.OutsideHorizon) },
        { Local(2026, 12, 2, 21, 30), Local(2026, 12, 2, 22, 30), nameof(SlotRuleViolation.OutsideBookableHours) },
        { Local(2026, 12, 2, 6, 45), Local(2026, 12, 2, 7, 30), nameof(SlotRuleViolation.OutsideBookableHours) },
        { Local(2026, 12, 2, 21), Local(2026, 12, 2, 22), null },
        { Local(2026, 12, 2, 7), Local(2026, 12, 2, 8), null },
        { Local(2026, 12, 2, 23), Local(2026, 12, 3, 0), nameof(SlotRuleViolation.OutsideBookableHours) },
        { Local(2026, 12, 1, 8, 50), Local(2026, 12, 1, 14), nameof(SlotRuleViolation.Misaligned) }, // first failing step wins
        { Local(2026, 12, 1, 8), Local(2026, 12, 1, 12, 15), nameof(SlotRuleViolation.DurationOutOfRange) },
    };

    [Theory]
    [MemberData(nameof(Slots))]
    public void Slot_rules_are_evaluated_in_design_order(DateTimeOffset start, DateTimeOffset end, string? expected) =>
        Assert.Equal(expected, BookingRules.CheckSlot(start, end, Now, Default)?.ToString());

    [Fact]
    public void Dst_change_day_bookable_hours_use_local_time()
    {
        // 2027-03-28: CET → CEST at 02:00 local. 09:00 local = 07:00Z; 07:00 local = 05:00Z.
        var now = new DateTimeOffset(2027, 3, 27, 8, 0, 0, TimeSpan.Zero);
        var start = Local(2027, 3, 28, 9);

        Assert.Equal(new DateTimeOffset(2027, 3, 28, 7, 0, 0, TimeSpan.Zero), start);
        Assert.Null(BookingRules.CheckSlot(start, start.AddHours(1), now, Default));
        Assert.Null(BookingRules.CheckSlot(Local(2027, 3, 28, 7), Local(2027, 3, 28, 8), now, Default));
        Assert.Equal(SlotRuleViolation.OutsideBookableHours, BookingRules.CheckSlot(Local(2027, 3, 28, 6, 45), Local(2027, 3, 28, 7, 30), now, Default));
        Assert.Null(BookingRules.CheckSlot(Local(2027, 10, 31, 9), Local(2027, 10, 31, 13), new DateTimeOffset(2027, 10, 30, 8, 0, 0, TimeSpan.Zero), Default));
    }

    [Fact]
    public void Slots_cover_the_half_open_interval_in_fifteen_minute_steps()
    {
        var slots = BookingRules.Slots(Local(2026, 12, 2, 10), Local(2026, 12, 2, 14));

        Assert.Equal(16, slots.Count);
        Assert.Equal(Local(2026, 12, 2, 10), slots[0]);
        Assert.Equal(Local(2026, 12, 2, 13, 45), slots[^1]);
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed, -1, BookingStatus.Completed)]
    [InlineData(BookingStatus.Confirmed, 0, BookingStatus.Completed)]
    [InlineData(BookingStatus.Confirmed, 1, BookingStatus.Confirmed)]
    [InlineData(BookingStatus.CheckedIn, -1, BookingStatus.Completed)]
    [InlineData(BookingStatus.Cancelled, -1, BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Completed, -1, BookingStatus.Completed)]
    public void Status_is_derived_completed_after_the_end_for_active_bookings(BookingStatus persisted, int endOffsetMinutes, BookingStatus expected) =>
        Assert.Equal(expected, BookingRules.DeriveStatus(persisted, Now.AddMinutes(endOffsetMinutes), Now));

    [Fact]
    public void Check_in_window_follows_the_glossary()
    {
        var start = Local(2026, 12, 2, 10);
        var lead = TimeSpan.FromMinutes(10);
        var grace = TimeSpan.FromMinutes(10);

        Assert.Equal((start - lead, start + grace), BookingRules.CheckInWindow(start, Now, lead, grace));

        // Created inside the lead time / after start: window opens at creation, grace counts from creation.
        var lateCreation = start.AddMinutes(-3);
        Assert.Equal((lateCreation, start + grace), BookingRules.CheckInWindow(start, lateCreation, lead, grace));
        var afterStart = start.AddMinutes(5);
        Assert.Equal((afterStart, afterStart + grace), BookingRules.CheckInWindow(start, afterStart, lead, grace));
    }

    [Fact]
    public void Effective_end_is_the_cancel_time_for_cancelled_bookings()
    {
        var booking = new Booking { StartUtc = Local(2026, 12, 2, 10), EndUtc = Local(2026, 12, 2, 11), Status = BookingStatus.Confirmed };
        Assert.Equal(booking.EndUtc, BookingRules.EffectiveEnd(booking));

        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAtUtc = Now;
        Assert.Equal(Now, BookingRules.EffectiveEnd(booking));
    }
}
