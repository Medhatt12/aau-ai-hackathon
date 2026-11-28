using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Occupancy.Domain;

/// <summary>Kind of an <see cref="OccupancyEvent"/> row (design §2.1).</summary>
internal enum OccupancyEventKind
{
    Observation,
    Offline,
    Rejected,
}

/// <summary>
/// Append-only evidence row of <c>occupancy_events</c> (design §2.1). IDs, states and times only — no personal data,
/// no payload.
/// </summary>
internal sealed class OccupancyEvent
{
    public long Id { get; set; }

    public string RoomId { get; set; } = string.Empty;

    public string DeviceId { get; set; } = string.Empty;

    public Guid BootId { get; set; }

    public OccupancyEventKind Kind { get; set; }

    /// <summary>Observation only.</summary>
    public OccupancyState? State { get; set; }

    public string EvidenceClass { get; set; } = string.Empty;

    /// <summary>Contract step 7 <c>eventTime</c> (Observation only).</summary>
    public DateTimeOffset? EventAtUtc { get; set; }

    /// <summary>Raw device clock (diagnostic; also used for <c>LateOccupied</c>).</summary>
    public DateTimeOffset? DeviceTimeUtc { get; set; }

    /// <summary>Backend receipt time (authoritative, ADR-0006).</summary>
    public DateTimeOffset ReceivedAtUtc { get; set; }

    /// <summary>The row changed or refreshed the current state.</summary>
    public bool Applied { get; set; }

    public bool ClockSkew { get; set; }

    public bool Late { get; set; }

    public bool OutOfOrder { get; set; }

    /// <summary><c>out_of_order</c> | <c>stale_boot</c> (Kind = Rejected).</summary>
    public string? RejectReason { get; set; }
}

/// <summary>Reject reasons that create <see cref="OccupancyEventKind.Rejected"/> rows.</summary>
internal static class OccupancyRejectReasons
{
    public const string OutOfOrder = "out_of_order";
    public const string StaleBoot = "stale_boot";

    public static bool IsKnown(string? reason) => reason is OutOfOrder or StaleBoot;
}
