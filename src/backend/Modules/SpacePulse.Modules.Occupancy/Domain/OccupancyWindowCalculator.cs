using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Occupancy.Domain;

/// <summary>Result of <see cref="OccupancyWindowCalculator.Calculate"/> (sensor rooms only).</summary>
internal sealed record OccupancyWindowResult(
    double KnownCoverage,
    bool EverOccupied,
    DateTimeOffset? FirstOccupiedReceivedAtUtc,
    OccupancyState StateAtEnd,
    IReadOnlyList<string> QualityFlags);

/// <summary>
/// Pure window summary over evidence rows (design §3.4, ARCH-DEC-ITER02-21b). All window decisions use the backend
/// receipt time; <c>DeviceTimeUtc</c> is used only for <c>LateOccupied</c>, i.e. only to <i>prevent</i> a release.
/// </summary>
internal static class OccupancyWindowCalculator
{
    /// <param name="rows">Rows of the room, any order: the window range plus the rows before it (boot comparison).</param>
    /// <param name="fromUtc">Window start (inclusive).</param>
    /// <param name="toUtc">Window end (inclusive).</param>
    /// <param name="staleThreshold">How long one applied Occupied/Vacant observation counts as known.</param>
    public static OccupancyWindowResult Calculate(IEnumerable<OccupancyEvent> rows, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeSpan staleThreshold)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var ordered = rows.OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Id).ToList();
        var terminators = ordered.Where(IsTerminator).ToList();

        return new OccupancyWindowResult(
            Coverage(terminators, fromUtc, toUtc, staleThreshold),
            EverOccupied: FirstOccupied(ordered, fromUtc, toUtc) is not null,
            FirstOccupied(ordered, fromUtc, toUtc),
            StateAtEnd(terminators, toUtc, staleThreshold),
            Flags(ordered, fromUtc, toUtc));
    }

    /// <summary>Applied observations (any state) and offline rows end the coverage of the previous observation.</summary>
    private static bool IsTerminator(OccupancyEvent row) =>
        (row.Kind == OccupancyEventKind.Observation && row.Applied) || row.Kind == OccupancyEventKind.Offline;

    private static bool IsKnownObservation(OccupancyEvent row) =>
        row.Kind == OccupancyEventKind.Observation && row.Applied && row.State is OccupancyState.Occupied or OccupancyState.Vacant;

    private static double Coverage(List<OccupancyEvent> terminators, DateTimeOffset fromUtc, DateTimeOffset toUtc, TimeSpan stale)
    {
        var window = toUtc - fromUtc;
        if (window <= TimeSpan.Zero)
        {
            return 0; // degenerate window: nothing is known (fail-safe)
        }

        var covered = TimeSpan.Zero;
        for (var i = 0; i < terminators.Count; i++)
        {
            var row = terminators[i];
            if (!IsKnownObservation(row))
            {
                continue; // Unknown observations and Offline rows cover nothing
            }

            var start = row.ReceivedAtUtc;
            var end = start + stale;
            if (i + 1 < terminators.Count && terminators[i + 1].ReceivedAtUtc < end)
            {
                end = terminators[i + 1].ReceivedAtUtc;
            }

            var clippedStart = start > fromUtc ? start : fromUtc;
            var clippedEnd = end < toUtc ? end : toUtc;
            if (clippedEnd > clippedStart)
            {
                covered += clippedEnd - clippedStart;
            }
        }

        return Math.Clamp(covered / window, 0, 1);
    }

    private static DateTimeOffset? FirstOccupied(List<OccupancyEvent> ordered, DateTimeOffset fromUtc, DateTimeOffset toUtc) =>
        ordered
            .Where(r => r.Kind == OccupancyEventKind.Observation && r.Applied && r.State == OccupancyState.Occupied
                && r.ReceivedAtUtc >= fromUtc && r.ReceivedAtUtc <= toUtc)
            .Select(r => (DateTimeOffset?)r.ReceivedAtUtc)
            .FirstOrDefault();

    private static OccupancyState StateAtEnd(List<OccupancyEvent> terminators, DateTimeOffset toUtc, TimeSpan stale)
    {
        var last = terminators.LastOrDefault(r => r.ReceivedAtUtc <= toUtc);
        return last is not null && IsKnownObservation(last) && toUtc - last.ReceivedAtUtc <= stale
            ? last.State!.Value
            : OccupancyState.Unknown;
    }

    private static List<string> Flags(List<OccupancyEvent> ordered, DateTimeOffset fromUtc, DateTimeOffset toUtc)
    {
        bool clockSkew = false, late = false, outOfOrder = false, reboot = false, lateOccupied = false;
        var lastBootByDevice = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var row in ordered)
        {
            var inWindow = row.ReceivedAtUtc >= fromUtc && row.ReceivedAtUtc <= toUtc;
            if (inWindow)
            {
                clockSkew |= row.ClockSkew;
                late |= row.Late;
                outOfOrder |= row.OutOfOrder || row.Kind == OccupancyEventKind.Rejected;
                reboot |= lastBootByDevice.TryGetValue(row.DeviceId, out var previousBoot) && previousBoot != row.BootId;
            }

            // ARCH-DEC-ITER02-21b: Occupied received after the window but stamped inside it (queued during an outage).
            lateOccupied |= row.Kind == OccupancyEventKind.Observation && row.State == OccupancyState.Occupied
                && row.ReceivedAtUtc > toUtc && row.DeviceTimeUtc is { } deviceTime && deviceTime >= fromUtc && deviceTime <= toUtc;

            lastBootByDevice[row.DeviceId] = row.BootId;
        }

        var flags = new List<string>(5);
        AddIf(flags, clockSkew, OccupancyQualityFlags.ClockSkew);
        AddIf(flags, late, OccupancyQualityFlags.Late);
        AddIf(flags, outOfOrder, OccupancyQualityFlags.OutOfOrder);
        AddIf(flags, reboot, OccupancyQualityFlags.Reboot);
        AddIf(flags, lateOccupied, OccupancyQualityFlags.LateOccupied);
        return flags;
    }

    private static void AddIf(List<string> flags, bool condition, string flag)
    {
        if (condition)
        {
            flags.Add(flag);
        }
    }
}
