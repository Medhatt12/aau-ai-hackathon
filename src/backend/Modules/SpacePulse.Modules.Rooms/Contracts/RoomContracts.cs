namespace SpacePulse.Modules.Rooms.Contracts;

/// <summary><c>Room</c> resource (rest-api-v1 §2).</summary>
public sealed record RoomDto(string RoomId, string Name, int Capacity, IReadOnlyList<string> Equipment);

/// <summary>Read access to the room catalog for other modules.</summary>
public interface IRoomQueries
{
    Task<IReadOnlyList<RoomDto>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Single room by id (ordinal match); <c>null</c> if unknown (ITER-01-A1, feat-002 design §1).</summary>
    Task<RoomDto?> FindAsync(string roomId, CancellationToken cancellationToken);
}
