using System.Collections.Concurrent;

namespace SpacePulse.Host.Realtime;

/// <summary>
/// Per-room sequence (ARCH-DEC-ITER02-14, contract G1): <c>next = max(last + 1, now unix-ms)</c>. Strictly increasing per
/// room within the process and — because the wall clock moves on — across restarts without storage. Callers hold the
/// room's composition lock, so <see cref="Next"/> is never raced for the same room; the CAS loop is defensive.
/// </summary>
public sealed class RoomSequence(TimeProvider time)
{
    private readonly ConcurrentDictionary<string, long> last = new(StringComparer.Ordinal);

    public long Next(string roomId)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        while (true)
        {
            var now = time.GetUtcNow().ToUnixTimeMilliseconds();
            if (!last.TryGetValue(roomId, out var previous))
            {
                if (last.TryAdd(roomId, now))
                {
                    return now;
                }

                continue;
            }

            var next = Math.Max(previous + 1, now);
            if (last.TryUpdate(roomId, next, previous))
            {
                return next;
            }
        }
    }
}
