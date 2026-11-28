using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Occupancy.Domain;

/// <summary>
/// Latest noise value of a sensor room, memory only (ARCH-DEC-ITER03-8). Immutable; replaced under the room gate.
/// </summary>
/// <param name="LevelDbA">Last applied <c>sound.levelDbA</c>.</param>
/// <param name="Calibrated">Last applied <c>sound.calibrated</c>.</param>
/// <param name="ReceivedAtUtc">Backend receipt time of that value (drives the 60 s Unknown rule).</param>
/// <param name="UnknownPublished">The transition to Unknown has already been pushed (reset by the next value).</param>
internal sealed record RoomNoiseSnapshot(double LevelDbA, bool Calibrated, DateTimeOffset ReceivedAtUtc, bool UnknownPublished);

/// <summary>Pure noise classification (US-034, PO-DEC-ITER03-4, BR-028).</summary>
internal static class NoiseClassifier
{
    /// <summary>BR-028: fixed 60 s (not a configurable timer, PO-DEC-ITER03-10).</summary>
    public static readonly TimeSpan UnknownAfter = TimeSpan.FromSeconds(60);

    public const double QuietBelowDbA = 45.0;
    public const double NoisyAboveDbA = 60.0;

    /// <summary>No value, or the last value is strictly older than 60 s (60 s known, 60 s + ε Unknown).</summary>
    public static bool IsUnknown(RoomNoiseSnapshot? snapshot, DateTimeOffset now) =>
        snapshot is null || now - snapshot.ReceivedAtUtc > UnknownAfter;

    /// <summary>Quiet &lt; 45.0, Normal 45.0–60.0 inclusive, Noisy &gt; 60.0 dB(A).</summary>
    public static NoiseLevel Classify(double levelDbA) => levelDbA switch
    {
        < QuietBelowDbA => NoiseLevel.Quiet,
        > NoisyAboveDbA => NoiseLevel.Noisy,
        _ => NoiseLevel.Normal,
    };

    public static RoomNoiseDto ToDto(string roomId, RoomNoiseSnapshot? snapshot, DateTimeOffset now) =>
        IsUnknown(snapshot, now)
            ? new RoomNoiseDto(roomId, NoiseLevel.Unknown, null, null, snapshot?.ReceivedAtUtc)
            : new RoomNoiseDto(roomId, Classify(snapshot!.LevelDbA), snapshot.LevelDbA, snapshot.Calibrated, snapshot.ReceivedAtUtc);
}
