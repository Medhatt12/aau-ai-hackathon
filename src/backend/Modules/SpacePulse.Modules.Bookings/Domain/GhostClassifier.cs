using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Bookings.Domain;

/// <summary>Outcome kind of a ghost evaluation (design §4.2).</summary>
internal enum GhostDecisionKind
{
    /// <summary>An Occupied message was received inside the window: catch-up presence check-in (D7).</summary>
    PresenceCheckIn,

    /// <summary>Verified ghost booking: auto-release.</summary>
    Verified,

    /// <summary>Doubtful evidence: keep the booking, set the Unconfirmed flag once.</summary>
    Unverified,
}

/// <summary>Result of <see cref="GhostClassifier.Classify"/>; <see cref="Reasons"/> is empty unless Unverified.</summary>
internal sealed record GhostDecision(GhostDecisionKind Kind, DateTimeOffset? CheckedInAtUtc, double Coverage, IReadOnlyList<string> Reasons)
{
    public string? ReasonList => Reasons.Count == 0 ? null : string.Join(',', Reasons);
}

/// <summary>
/// Pure, fail-safe ghost classification (design §4.2, ARCH-DEC-ITER02-8, BR-012, DEC-006): release only on verified
/// absence. Input = the window summary of <c>[CheckInOpensAtUtc, GraceExpiresAtUtc]</c>.
/// </summary>
internal static class GhostClassifier
{
    /// <summary>Known coverage below this is <c>LowCoverage</c> (Unknown share &gt; 20 %; exactly 80 % is still verified).</summary>
    public const double MinimumKnownCoverage = 0.80;

    public const string NoSensor = "NoSensor";
    public const string UnknownAtGraceExpiry = "UnknownAtGraceExpiry";
    public const string LowCoverage = "LowCoverage";
    public const string ClockSkew = OccupancyQualityFlags.ClockSkew;
    public const string Late = OccupancyQualityFlags.Late;
    public const string OutOfOrder = OccupancyQualityFlags.OutOfOrder;
    public const string Reboot = OccupancyQualityFlags.Reboot;
    public const string LateOccupied = OccupancyQualityFlags.LateOccupied;

    /// <summary>
    /// Quality flags of the window summary that each make the evaluation Unverified (same-named reason; AC9, F-15).
    /// Single source <see cref="OccupancyQualityFlags.All"/> (ARCH-DEC-ITER02-28): a new flag is fail-safe automatically.
    /// </summary>
    private static readonly IReadOnlyList<string> QualityReasons = OccupancyQualityFlags.All;

    public static GhostDecision Classify(OccupancyWindowSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var coverage = double.IsFinite(summary.KnownCoverage) ? Math.Clamp(summary.KnownCoverage, 0, 1) : 0;

        // 1. Presence inside the window (backend receive time, BR-011) ⇒ check-in, never a release.
        if (summary.EverOccupied && summary.FirstOccupiedReceivedAtUtc is { } firstOccupied)
        {
            return new GhostDecision(GhostDecisionKind.PresenceCheckIn, firstOccupied, coverage, []);
        }

        // 2. Collect every reason for doubt.
        var reasons = new List<string>();
        if (!summary.HasSensor)
        {
            reasons.Add(NoSensor);
        }

        if (summary.StateAtEnd != OccupancyState.Vacant)
        {
            reasons.Add(UnknownAtGraceExpiry);
        }

        if (!(coverage >= MinimumKnownCoverage))
        {
            reasons.Add(LowCoverage);
        }

        var flags = summary.QualityFlags ?? [];
        reasons.AddRange(QualityReasons.Where(r => flags.Contains(r, StringComparer.Ordinal)));

        // EverOccupied without a receive time is inconsistent evidence: never release on it.
        if (summary.EverOccupied)
        {
            reasons.Add(UnknownAtGraceExpiry);
        }

        // 3. No doubt ⇒ Verified; otherwise Unverified (fail-safe).
        return reasons.Count == 0
            ? new GhostDecision(GhostDecisionKind.Verified, null, coverage, [])
            : new GhostDecision(GhostDecisionKind.Unverified, null, coverage, reasons.Distinct(StringComparer.Ordinal).ToList());
    }
}
