namespace SpacePulse.Modules.Energy.Domain;

/// <summary>Eco timers D (vacancy delay), M (minimum Eco re-switch interval), L (booking lookahead).</summary>
internal sealed record EcoTimers(TimeSpan VacantDelay, TimeSpan MinInterval, TimeSpan Lookahead);

/// <summary>Inputs of one rule evaluation for one device-fed room.</summary>
/// <param name="Presence">Current occupancy (staleness already applied).</param>
/// <param name="BookingInProgress">Board booking "now" is <c>Booked</c> or <c>CheckedIn</c> (incl. Unverified-flagged).</param>
/// <param name="NextBookingStartUtc">Next booking start later today (board rule), if any.</param>
/// <param name="Now">Engine time.</param>
/// <param name="VacantSinceUtc">In-memory vacancy clock (first engine observation of Vacant), <c>null</c> when not Vacant.</param>
/// <param name="CurrentMode">Mode of the room's latest row (<c>null</c>: no history).</param>
/// <param name="LastEcoDecidedAtUtc">Decision time of the room's latest Eco row (anti-flapping base).</param>
internal readonly record struct EcoRuleInput(
    RoomPresence Presence,
    bool BookingInProgress,
    DateTimeOffset? NextBookingStartUtc,
    DateTimeOffset Now,
    DateTimeOffset? VacantSinceUtc,
    EnergyMode? CurrentMode,
    DateTimeOffset? LastEcoDecidedAtUtc);

/// <summary>
/// Rule result. <paramref name="Desired"/> <c>null</c> = keep the current mode (rule #6, no row);
/// <paramref name="Trigger"/> is the trigger of a new row if <paramref name="Desired"/> differs from the current mode.
/// </summary>
internal readonly record struct EcoRuleDecision(EnergyMode? Desired, ModeTrigger? Trigger, ModeReason Reason, DateTimeOffset? NextBookingStartUtc);

/// <summary>
/// BR-024 v2 Eco/Comfort rule (feat-007-008 design §4.2, ARCH-DEC-ITER04-5) — pure, first match wins:
/// 1 Unknown ⇒ Comfort · 2 Occupied ⇒ Comfort · 3 booking in progress ⇒ Comfort · 4 next start ≤ now + L ⇒ Comfort ·
/// 5 Vacant ≥ D and (no Eco yet or now ≥ last Eco + M) ⇒ Eco · 6 otherwise unchanged.
/// Unknown never yields Eco; Comfort is never delayed by M.
/// </summary>
internal static class EcoModeRule
{
    public static EcoRuleDecision Evaluate(EcoRuleInput input, EcoTimers timers)
    {
        ArgumentNullException.ThrowIfNull(timers);
        if (input.Presence == RoomPresence.Unknown)
        {
            return new(EnergyMode.Comfort, ModeTrigger.Unknown, ModeReason.SensorUnknown, null);
        }

        if (input.Presence == RoomPresence.Occupied)
        {
            return new(EnergyMode.Comfort, ModeTrigger.Occupied, ModeReason.Occupied, null);
        }

        if (input.BookingInProgress)
        {
            return new(EnergyMode.Comfort, ModeTrigger.Booking, ModeReason.BookedNow, null);
        }

        if (input.NextBookingStartUtc is { } next && next <= input.Now + timers.Lookahead)
        {
            return new(EnergyMode.Comfort, ModeTrigger.Booking, ModeReason.BookingSoon, next);
        }

        var vacantLongEnough = input.VacantSinceUtc is { } since && input.Now - since >= timers.VacantDelay;
        var outsideHold = input.LastEcoDecidedAtUtc is not { } lastEco || input.Now >= lastEco + timers.MinInterval;
        if (vacantLongEnough && outsideHold)
        {
            return new(EnergyMode.Eco, ModeTrigger.Vacant, ModeReason.VacantNoBookingSoon, null);
        }

        // #6: Vacant < D or inside the M hold — no change.
        return new(null, null, input.CurrentMode == EnergyMode.Eco ? ModeReason.VacantNoBookingSoon : ModeReason.VacantWaiting, null);
    }
}
