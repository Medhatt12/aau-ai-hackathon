using System.Diagnostics.Metrics;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>Meter <c>SpacePulse.Bookings</c> (design §4.3/§4.4; M-05). Tags carry outcome codes only (SR-REL-06).</summary>
internal static class BookingMetrics
{
    public const string MeterName = "SpacePulse.Bookings";

    private static readonly Meter Meter = new(MeterName);

    /// <summary><c>ghost_evaluations_total{outcome}</c> — outcome ∈ CheckedIn | AutoReleased | Unconfirmed.</summary>
    public static readonly Counter<long> GhostEvaluations = Meter.CreateCounter<long>("ghost_evaluations_total");

    /// <summary><c>auto_release_delay_seconds</c> = ReleasedAtUtc − GraceExpiresAtUtc (BR-013, M-05).</summary>
    public static readonly Histogram<double> AutoReleaseDelay = Meter.CreateHistogram<double>("auto_release_delay_seconds", unit: "s");

    /// <summary>Residual race detector (risk R2): an Occupied receipt inside the window of an already evaluated booking. Must stay 0.</summary>
    public static readonly Counter<long> PresenceAfterEvaluation = Meter.CreateCounter<long>("presence_after_evaluation_total");

    /// <summary>Evaluator ticks / decisions skipped by the listening guard (ARCH-DEC-ITER02-21a, risk R11).</summary>
    public static readonly Counter<long> TicksSkippedNotListening = Meter.CreateCounter<long>("ghost_ticks_skipped_not_listening_total");
}
