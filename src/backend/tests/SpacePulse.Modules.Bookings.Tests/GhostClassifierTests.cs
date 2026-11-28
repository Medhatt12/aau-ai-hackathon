using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Modules.Bookings.Tests.EvaluatorHarness;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>Design §4.2 (ARCH-DEC-ITER02-8): pure fail-safe classification — US-011-AC1/AC2/AC3/AC5/AC9, SR-REL-01(a)–(g), BT-17 unit part.</summary>
public sealed class GhostClassifierTests
{
    private static readonly DateTimeOffset From = D(9, 50);
    private static readonly DateTimeOffset To = D(10, 10);

    private static OccupancyWindowSummary Summary(
        double coverage = 1.0,
        OccupancyState stateAtEnd = OccupancyState.Vacant,
        bool hasSensor = true,
        DateTimeOffset? firstOccupied = null,
        params string[] flags) =>
        new("orion", From, To, hasSensor, coverage, firstOccupied is not null, firstOccupied, stateAtEnd, flags);

    [Fact]
    public void US011_AC1_known_vacant_whole_window_without_flags_is_Verified()
    {
        var decision = GhostClassifier.Classify(Summary());

        Assert.Equal(GhostDecisionKind.Verified, decision.Kind);
        Assert.Empty(decision.Reasons);
        Assert.Null(decision.ReasonList);
        Assert.Equal(1.0, decision.Coverage);
    }

    [Fact]
    public void US011_AC2_presence_inside_the_window_is_a_presence_check_in_even_with_doubtful_data()
    {
        var at = D(10, 4);

        var decision = GhostClassifier.Classify(Summary(coverage: 0.1, stateAtEnd: OccupancyState.Unknown, firstOccupied: at, flags: "Reboot"));

        Assert.Equal(GhostDecisionKind.PresenceCheckIn, decision.Kind);
        Assert.Equal(at, decision.CheckedInAtUtc);
    }

    [Theory]
    [InlineData(0.79, false)]
    [InlineData(0.7999, false)]
    [InlineData(0.80, true)] // exactly 20 % Unknown is still verified
    [InlineData(0.95, true)]
    public void US011_AC3_unknown_share_above_20_percent_is_Unverified_LowCoverage(double coverage, bool verified)
    {
        var decision = GhostClassifier.Classify(Summary(coverage: coverage));

        Assert.Equal(verified ? GhostDecisionKind.Verified : GhostDecisionKind.Unverified, decision.Kind);
        Assert.Equal(verified ? 0 : 1, decision.Reasons.Count);
        Assert.True(verified || decision.Reasons[0] == "LowCoverage", decision.ReasonList);
    }

    [Fact]
    public void Coverage_of_exactly_80_percent_computed_from_milliseconds_is_Verified()
    {
        // 16 of 20 minutes known, computed like the window calculator (covered ms / window ms).
        var coverage = TimeSpan.FromMinutes(16).TotalMilliseconds / (To - From).TotalMilliseconds;

        Assert.Equal(GhostDecisionKind.Verified, GhostClassifier.Classify(Summary(coverage: coverage)).Kind);
    }

    [Theory]
    [InlineData(OccupancyState.Unknown)]
    [InlineData(OccupancyState.Occupied)]
    public void US011_AC3_not_Vacant_at_grace_expiry_is_Unverified(OccupancyState stateAtEnd)
    {
        var decision = GhostClassifier.Classify(Summary(stateAtEnd: stateAtEnd));

        Assert.Equal(GhostDecisionKind.Unverified, decision.Kind);
        Assert.Contains("UnknownAtGraceExpiry", decision.Reasons);
    }

    [Theory]
    [InlineData("ClockSkew")]
    [InlineData("Late")]
    [InlineData("OutOfOrder")]
    [InlineData("Reboot")]
    [InlineData("LateOccupied")] // ARCH-DEC-ITER02-21b, SR-REL-01(g): never a presence check-in, never a release
    public void US011_AC9_each_quality_flag_makes_the_window_Unverified_with_the_same_reason(string flag)
    {
        var decision = GhostClassifier.Classify(Summary(flags: flag));

        Assert.Equal(GhostDecisionKind.Unverified, decision.Kind);
        Assert.Equal(new[] { flag }, decision.Reasons);
        Assert.Null(decision.CheckedInAtUtc);
    }

    [Fact]
    public void Every_OccupancyQualityFlags_constant_makes_the_window_Unverified()
    {
        // ARCH-DEC-ITER02-28: reflection over the public contract constants — a flag added later is fail-safe automatically.
        var constants = typeof(OccupancyQualityFlags)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();

        Assert.Equal(5, constants.Count);
        Assert.Equal(constants.Order(StringComparer.Ordinal), OccupancyQualityFlags.All.Order(StringComparer.Ordinal));
        foreach (var flag in constants)
        {
            var decision = GhostClassifier.Classify(Summary(flags: flag));
            Assert.Equal(GhostDecisionKind.Unverified, decision.Kind);
            Assert.Contains(flag, decision.Reasons);
        }
    }

    [Fact]
    public void Room_without_sensor_is_Unverified_NoSensor()
    {
        var decision = GhostClassifier.Classify(Summary(coverage: 0, stateAtEnd: OccupancyState.Unknown, hasSensor: false));

        Assert.Equal(GhostDecisionKind.Unverified, decision.Kind);
        Assert.Equal("NoSensor,UnknownAtGraceExpiry,LowCoverage", decision.ReasonList);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-0.5)]
    public void Invalid_coverage_counts_as_unknown_fail_safe(double coverage)
    {
        var decision = GhostClassifier.Classify(Summary(coverage: coverage));

        Assert.Equal(GhostDecisionKind.Unverified, decision.Kind);
        Assert.Contains("LowCoverage", decision.Reasons);
    }

    [Fact]
    public void Unknown_flags_are_ignored_but_known_ones_are_collected_in_a_stable_order()
    {
        var decision = GhostClassifier.Classify(Summary(coverage: 0.5, flags: ["Reboot", "Something", "ClockSkew"]));

        Assert.Equal("LowCoverage,ClockSkew,Reboot", decision.ReasonList);
    }
}
