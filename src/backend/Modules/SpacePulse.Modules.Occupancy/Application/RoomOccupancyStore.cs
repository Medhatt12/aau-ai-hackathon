using System.Collections.Frozen;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;

namespace SpacePulse.Modules.Occupancy.Application;

/// <summary>One sensor room: its registry assignment, the per-room writer gate and the current snapshot (design §3.1).</summary>
internal sealed class SensorRoom(string roomId, string deviceId, string evidenceClass, RoomOccupancySnapshot initial)
{
    private volatile RoomOccupancySnapshot current = initial;
    private volatile RoomNoiseSnapshot? noise;

    public string RoomId { get; } = roomId;

    public string DeviceId { get; } = deviceId;

    public string EvidenceClass { get; } = evidenceClass;

    /// <summary>Serialises DB insert + memory update + event per room. Never disposed (lives as long as the process).</summary>
    public SemaphoreSlim Gate { get; } = new(1, 1);

    /// <summary>Lock-free read; written only while holding <see cref="Gate"/>.</summary>
    public RoomOccupancySnapshot Current
    {
        get => current;
        set => current = value;
    }

    /// <summary>Latest noise (memory only, ARCH-DEC-ITER03-8); lock-free read, written only while holding <see cref="Gate"/>.</summary>
    public RoomNoiseSnapshot? Noise
    {
        get => noise;
        set => noise = value;
    }
}

/// <summary>In-memory current occupancy per sensor room (singleton). Rooms not configured are Unknown/NoSensor.</summary>
internal sealed class RoomOccupancyStore
{
    private volatile FrozenDictionary<string, SensorRoom> rooms = FrozenDictionary<string, SensorRoom>.Empty;

    public IReadOnlyCollection<SensorRoom> All => rooms.Values;

    public SensorRoom? Find(string roomId) => rooms.GetValueOrDefault(roomId);

    /// <summary>
    /// Replaces the sensor map. One sensor per room (first device id in ordinal order wins; others are reported as
    /// ignored). A room that keeps the same device keeps its state.
    /// </summary>
    /// <returns>Device ids that were ignored because their room already has a sensor.</returns>
    public IReadOnlyList<string> Configure(IReadOnlyCollection<RoomSensor> sensors)
    {
        ArgumentNullException.ThrowIfNull(sensors);
        var previous = rooms;
        var next = new Dictionary<string, SensorRoom>(StringComparer.Ordinal);
        var ignored = new List<string>();
        foreach (var sensor in sensors.OrderBy(s => s.RoomId, StringComparer.Ordinal).ThenBy(s => s.DeviceId, StringComparer.Ordinal))
        {
            if (next.ContainsKey(sensor.RoomId))
            {
                ignored.Add(sensor.DeviceId);
                continue;
            }

            next[sensor.RoomId] = previous.TryGetValue(sensor.RoomId, out var existing)
                && existing.DeviceId == sensor.DeviceId && existing.EvidenceClass == sensor.EvidenceClass
                ? existing
                : new SensorRoom(sensor.RoomId, sensor.DeviceId, sensor.EvidenceClass, RoomOccupancySnapshot.Initial);
        }

        rooms = next.ToFrozenDictionary(StringComparer.Ordinal);
        return ignored;
    }
}
