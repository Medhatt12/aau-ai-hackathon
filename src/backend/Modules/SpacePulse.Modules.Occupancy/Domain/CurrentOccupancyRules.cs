using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Occupancy.Domain;

/// <summary>
/// Immutable in-memory state of one sensor room (design §3.1). Replaced atomically; writers are serialised per room.
/// </summary>
/// <param name="State">Stored state (staleness is applied on read, see <see cref="CurrentOccupancyRules.Effective"/>).</param>
/// <param name="UnknownReason">Reason when <paramref name="State"/> is Unknown.</param>
/// <param name="LastUpdatedUtc"><c>EventAtUtc</c> of the last applied observation.</param>
/// <param name="ReceivedAtUtc">Backend receipt time of the last applied observation (drives staleness).</param>
/// <param name="LastAppliedEventAtUtc">Ordering watermark (US-008-AC5).</param>
/// <param name="StalePublished">The stale transition of the current known state has been pushed already.</param>
internal sealed record RoomOccupancySnapshot(
    OccupancyState State,
    UnknownReason? UnknownReason,
    DateTimeOffset? LastUpdatedUtc,
    DateTimeOffset? ReceivedAtUtc,
    DateTimeOffset? LastAppliedEventAtUtc,
    bool StalePublished)
{
    /// <summary>Startup state of every sensor room: Unknown/Stale until fresh telemetry (not restored from the DB).</summary>
    public static RoomOccupancySnapshot Initial { get; } = new(OccupancyState.Unknown, Contracts.UnknownReason.Stale, null, null, null, true);
}

/// <summary>Pure occupancy rules (US-008, BR-016; design §3.2/§3.3).</summary>
internal static class CurrentOccupancyRules
{
    /// <summary>Known state whose last receipt is strictly older than the threshold ⇒ Unknown/Stale (30 s known, 31 s Unknown).</summary>
    public static bool IsStale(RoomOccupancySnapshot snapshot, DateTimeOffset now, TimeSpan staleThreshold) =>
        snapshot.State is OccupancyState.Occupied or OccupancyState.Vacant
        && snapshot.ReceivedAtUtc is { } received
        && now - received > staleThreshold;

    /// <summary>State and reason as seen at <paramref name="now"/> (times are kept for "last updated").</summary>
    public static (OccupancyState State, UnknownReason? Reason) Effective(RoomOccupancySnapshot snapshot, DateTimeOffset now, TimeSpan staleThreshold) =>
        IsStale(snapshot, now, staleThreshold)
            ? (OccupancyState.Unknown, UnknownReason.Stale)
            : (snapshot.State, snapshot.UnknownReason);

    /// <summary>Rule 2: applied iff not late and not strictly older than the last applied event (US-008-AC5).</summary>
    public static bool IsApplied(RoomOccupancySnapshot snapshot, DateTimeOffset eventAtUtc, bool late) =>
        !late && (snapshot.LastAppliedEventAtUtc is not { } last || eventAtUtc >= last);

    /// <summary>Rule 4: Occupied/Vacant as sent; device-sent Unknown ⇒ Unknown/SensorUnknown (never Vacant).</summary>
    public static RoomOccupancySnapshot Apply(RoomOccupancySnapshot snapshot, OccupancyState state, DateTimeOffset eventAtUtc, DateTimeOffset receivedAtUtc) =>
        snapshot with
        {
            State = state,
            UnknownReason = state == OccupancyState.Unknown ? Contracts.UnknownReason.SensorUnknown : null,
            LastUpdatedUtc = eventAtUtc,
            ReceivedAtUtc = receivedAtUtc,
            LastAppliedEventAtUtc = eventAtUtc,
            StalePublished = false,
        };

    /// <summary>Offline notice of the room's sensor ⇒ Unknown/DeviceOffline at once (times kept).</summary>
    public static RoomOccupancySnapshot Offline(RoomOccupancySnapshot snapshot) =>
        snapshot with { State = OccupancyState.Unknown, UnknownReason = Contracts.UnknownReason.DeviceOffline, StalePublished = true };
}
