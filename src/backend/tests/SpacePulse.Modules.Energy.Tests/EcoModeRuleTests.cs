using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Domain;
using Xunit;

namespace SpacePulse.Modules.Energy.Tests;

/// <summary>ET-01 (feat-007-008 design §4.2): BR-024 v2 precedence with production defaults D = 600 s, M = 300 s, L = 900 s.</summary>
public sealed class EcoModeRuleTests
{
    private static readonly EcoTimers Defaults = new EnergyTimerOptions().ToTimers();
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Production_defaults_are_600_300_900_seconds()
    {
        Assert.Equal((TimeSpan.FromSeconds(600), TimeSpan.FromSeconds(300), TimeSpan.FromSeconds(900)), (Defaults.VacantDelay, Defaults.MinInterval, Defaults.Lookahead));
    }

    [Theory]
    [InlineData("Unknown", true, 0, "Comfort", "Unknown", "SensorUnknown")]
    [InlineData("Unknown", false, null, "Comfort", "Unknown", "SensorUnknown")]
    [InlineData("Occupied", true, 0, "Comfort", "Occupied", "Occupied")]
    [InlineData("Occupied", false, null, "Comfort", "Occupied", "Occupied")]
    [InlineData("Vacant", true, 0, "Comfort", "Booking", "BookedNow")]
    public void Precedence_unknown_then_occupied_then_booking_in_progress(string presence, bool bookingInProgress, int? nextInMinutes, string desired, string trigger, string reason)
    {
        var decision = Evaluate(Enum.Parse<RoomPresence>(presence), bookingInProgress, nextInMinutes is { } m ? Now.AddMinutes(m) : null, vacantForSeconds: 3600);

        Assert.Equal((desired, trigger, reason), (decision.Desired.ToString(), decision.Trigger.ToString(), decision.Reason.ToString()));
    }

    [Fact]
    public void Unknown_never_yields_Eco_even_after_long_vacancy_and_no_bookings()
    {
        var decision = Evaluate(RoomPresence.Unknown, false, null, vacantForSeconds: 100_000, currentMode: EnergyMode.Eco);

        Assert.Equal(EnergyMode.Comfort, decision.Desired);
    }

    [Theory]
    [InlineData(900, true)] // start = now + L ⇒ BookingSoon (boundary inclusive)
    [InlineData(899, true)]
    [InlineData(901, false)]
    public void Booking_soon_boundary_is_now_plus_L(int secondsUntilStart, bool comfort)
    {
        var next = Now.AddSeconds(secondsUntilStart);

        var decision = Evaluate(RoomPresence.Vacant, false, next, vacantForSeconds: 3600);

        if (comfort)
        {
            Assert.Equal((EnergyMode.Comfort, ModeTrigger.Booking, ModeReason.BookingSoon, next), (decision.Desired, decision.Trigger, decision.Reason, decision.NextBookingStartUtc));
        }
        else
        {
            Assert.Equal((EnergyMode.Eco, ModeReason.VacantNoBookingSoon, (DateTimeOffset?)null), (decision.Desired, decision.Reason, decision.NextBookingStartUtc));
        }
    }

    [Theory]
    [InlineData(600, "Eco", "VacantNoBookingSoon")]
    [InlineData(599, "", "VacantWaiting")]
    [InlineData(0, "", "VacantWaiting")]
    public void Eco_after_vacant_for_D(int vacantForSeconds, string desired, string reason)
    {
        var decision = Evaluate(RoomPresence.Vacant, false, null, vacantForSeconds, currentMode: EnergyMode.Comfort);

        Assert.Equal((desired, reason), (decision.Desired?.ToString() ?? string.Empty, decision.Reason.ToString()));
        Assert.Equal(desired.Length == 0 ? null : ModeTrigger.Vacant, decision.Trigger);
    }

    [Fact]
    public void No_vacancy_clock_means_no_Eco()
    {
        var decision = EcoModeRule.Evaluate(new EcoRuleInput(RoomPresence.Vacant, false, null, Now, null, null, null), Defaults);

        Assert.Equal((null, ModeReason.VacantWaiting), (decision.Desired, decision.Reason));
    }

    [Theory]
    [InlineData(299, false)] // US-020-AC6: inside M ⇒ stays Comfort
    [InlineData(300, true)]
    public void Anti_flapping_M_hold_after_the_last_Eco_decision(int secondsSinceLastEco, bool eco)
    {
        var decision = Evaluate(RoomPresence.Vacant, false, null, vacantForSeconds: 3600, currentMode: EnergyMode.Comfort, lastEco: Now.AddSeconds(-secondsSinceLastEco));

        Assert.Equal(eco ? EnergyMode.Eco : null, decision.Desired);
        Assert.Equal(eco ? ModeReason.VacantNoBookingSoon : ModeReason.VacantWaiting, decision.Reason);
    }

    [Fact]
    public void Comfort_is_never_delayed_by_M()
    {
        var decision = Evaluate(RoomPresence.Occupied, false, null, vacantForSeconds: 0, currentMode: EnergyMode.Eco, lastEco: Now.AddSeconds(-1));

        Assert.Equal(EnergyMode.Comfort, decision.Desired);
    }

    [Fact]
    public void Unchanged_reason_is_VacantNoBookingSoon_while_in_Eco()
    {
        var decision = Evaluate(RoomPresence.Vacant, false, null, vacantForSeconds: 10, currentMode: EnergyMode.Eco);

        Assert.Equal((null, ModeReason.VacantNoBookingSoon), (decision.Desired, decision.Reason));
    }

    private static EcoRuleDecision Evaluate(RoomPresence presence, bool bookingInProgress, DateTimeOffset? next, int vacantForSeconds, EnergyMode? currentMode = null, DateTimeOffset? lastEco = null) =>
        EcoModeRule.Evaluate(
            new EcoRuleInput(presence, bookingInProgress, next, Now, presence == RoomPresence.Vacant ? Now.AddSeconds(-vacantForSeconds) : null, currentMode, lastEco),
            Defaults);
}
