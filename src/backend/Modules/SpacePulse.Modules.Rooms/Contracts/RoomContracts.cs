namespace SpacePulse.Modules.Rooms.Contracts;

/// <summary><c>Room</c> resource (rest-api-v1 §2).</summary>
public sealed record RoomDto(string RoomId, string Name, int Capacity, IReadOnlyList<string> Equipment);

/// <summary>Read access to the room catalog for other modules.</summary>
public interface IRoomQueries
{
    Task<IReadOnlyList<RoomDto>> ListAsync(CancellationToken cancellationToken);
}
