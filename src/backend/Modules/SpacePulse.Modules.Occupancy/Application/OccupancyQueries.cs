using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;

namespace SpacePulse.Modules.Occupancy.Application;

/// <summary><see cref="IOccupancyQueries"/>: current state with staleness applied on read (design §3.3, US-008-AC2/AC6).</summary>
internal sealed class OccupancyQueries(RoomOccupancyStore store, OccupancySettings settings, TimeProvider timeProvider) : IOccupancyQueries
{
    public RoomOccupancyDto GetCurrent(string roomId)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        var room = store.Find(roomId);
        return room is null
            ? NoSensor(roomId)
            : ToDto(room, room.Current, timeProvider.GetUtcNow(), settings.StaleThreshold);
    }

    /// <summary>Atlas or any room without an active sensor: permanently Unknown/NoSensor, no evidence class, no times.</summary>
    public static RoomOccupancyDto NoSensor(string roomId) => new(roomId, OccupancyState.Unknown, UnknownReason.NoSensor, null, null, null);

    public RoomNoiseDto GetNoise(string roomId)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        return NoiseClassifier.ToDto(roomId, store.Find(roomId)?.Noise, timeProvider.GetUtcNow());
    }

    public static RoomOccupancyDto ToDto(SensorRoom room, RoomOccupancySnapshot snapshot, DateTimeOffset now, TimeSpan staleThreshold)
    {
        var (state, reason) = CurrentOccupancyRules.Effective(snapshot, now, staleThreshold);
        return new RoomOccupancyDto(room.RoomId, state, reason, room.EvidenceClass, snapshot.LastUpdatedUtc, snapshot.ReceivedAtUtc);
    }
}
