using System.Collections.Concurrent;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Rooms.Contracts;

namespace SpacePulse.Host.Realtime;

/// <summary>
/// Board composition (design §1 "Board composition", §6.2; ADR-0005: projector in Host, no business rules). Joins
/// <see cref="IRoomQueries"/> (name, capacity), <see cref="IBookingBoardQueries"/> (booking rule owned by Bookings),
/// <see cref="IOccupancyQueries"/> (occupancy rule owned by Occupancy) and <see cref="IRoomEnergyQueries"/> (Eco/Comfort
/// owned by Energy, v1.2). Per-room lock held across "sequence ticket + read"
/// ⇒ a higher sequence never carries older data (contract G1). Multi-room snapshots take the locks in ordinal room order
/// (single-room composition takes one lock) ⇒ no deadlock.
/// </summary>
public sealed class RoomStatusComposer(IServiceScopeFactory scopeFactory, RoomSequence sequence, IOccupancyQueries occupancy, IRoomEnergyQueries energy, TimeProvider time)
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new(StringComparer.Ordinal);

    /// <summary>One room (<c>null</c> if the room is not in the catalog).</summary>
    public async Task<RoomStatusDto?> ComposeRoomAsync(string roomId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var room = await scope.ServiceProvider.GetRequiredService<IRoomQueries>().FindAsync(roomId, cancellationToken);
        if (room is null)
        {
            return null;
        }

        var result = await ComposeAsync(scope.ServiceProvider, [room], cancellationToken);
        return result[0];
    }

    /// <summary>R4: all rooms, sorted by name (ordinal).</summary>
    public async Task<RoomStatusSnapshotDto> ComposeAllAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var rooms = await scope.ServiceProvider.GetRequiredService<IRoomQueries>().ListAsync(cancellationToken);
        var statuses = await ComposeAsync(scope.ServiceProvider, rooms, cancellationToken);
        return new RoomStatusSnapshotDto(time.GetUtcNow(), statuses.OrderBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.RoomId, StringComparer.Ordinal).ToList());
    }

    private async Task<IReadOnlyList<RoomStatusDto>> ComposeAsync(IServiceProvider services, IReadOnlyList<RoomDto> rooms, CancellationToken cancellationToken)
    {
        var ordered = rooms.OrderBy(r => r.RoomId, StringComparer.Ordinal).ToList();
        var held = new List<SemaphoreSlim>(ordered.Count);
        try
        {
            foreach (var room in ordered)
            {
                var gate = locks.GetOrAdd(room.RoomId, _ => new SemaphoreSlim(1, 1));
                await gate.WaitAsync(cancellationToken);
                held.Add(gate);
            }

            // Tickets first, then read (G1).
            var tickets = ordered.ToDictionary(r => r.RoomId, r => sequence.Next(r.RoomId), StringComparer.Ordinal);
            var now = time.GetUtcNow();
            var board = await services.GetRequiredService<IBookingBoardQueries>().GetNowAsync(now, cancellationToken);
            return ordered.Select(room => Build(
                room,
                tickets[room.RoomId],
                board.GetValueOrDefault(room.RoomId),
                occupancy.GetCurrent(room.RoomId),
                occupancy.GetNoise(room.RoomId),
                energy.Get(room.RoomId))).ToList();
        }
        finally
        {
            foreach (var gate in held)
            {
                gate.Release();
            }
        }
    }

    /// <summary>Pure mapping (no rules): rooms without a board entry are <c>Free</c>; <c>energy</c> null = no indicator device / no decision yet.</summary>
    internal static RoomStatusDto Build(RoomDto room, long sequence, RoomBookingNowDto? booking, RoomOccupancyDto occupancy, RoomNoiseDto noise, RoomEnergyDto? energy) =>
        new(
            room.RoomId,
            room.Name,
            room.Capacity,
            sequence,
            booking is null
                ? new RoomStatusBookingDto(nameof(BoardBookingNow.Free), null, null, false)
                : new RoomStatusBookingDto(booking.Now.ToString(), booking.CurrentUntilUtc, booking.NextStartUtc, booking.Unconfirmed),
            new RoomStatusOccupancyDto(
                occupancy.State.ToString(),
                occupancy.UnknownReason?.ToString(),
                occupancy.EvidenceClass,
                occupancy.LastUpdatedUtc,
                occupancy.ReceivedAtUtc),
            new RoomStatusNoiseDto(noise.Level.ToString(), noise.LevelDbA, noise.Calibrated, noise.ReceivedAtUtc),
            energy);
}
