using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SpacePulse.BuildingBlocks;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Rooms.Contracts;
using SpacePulse.Modules.Rooms.Domain;
using SpacePulse.Modules.Rooms.Infrastructure;

namespace SpacePulse.Modules.Rooms.Application;

/// <summary>Applies Rooms migrations and upserts the canonical seed by <c>roomId</c> (idempotent).</summary>
internal sealed partial class RoomsInitializer(RoomsDbContext db, ILogger<RoomsInitializer> logger) : IModuleInitializer
{
    public int Order => ModuleOrder.Rooms;

    public string ModuleName => "Rooms";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        var existing = await db.Rooms.ToDictionaryAsync(r => r.RoomId, StringComparer.Ordinal, cancellationToken);
        foreach (var seed in RoomSeed.Create())
        {
            if (!existing.TryGetValue(seed.RoomId, out var room))
            {
                room = new Room { RoomId = seed.RoomId, OrganizationId = Organization.DefaultId };
                db.Rooms.Add(room);
            }

            room.Name = seed.Name;
            room.Capacity = seed.Capacity;
            room.Equipment = seed.Equipment;
        }

        await db.SaveChangesAsync(cancellationToken);
        LogSeeded(logger, existing.Count);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rooms seed applied ({ExistingCount} rooms existed before)")]
    private static partial void LogSeeded(ILogger logger, int existingCount);
}

internal sealed class RoomQueries(RoomsDbContext db) : IRoomQueries
{
    public async Task<IReadOnlyList<RoomDto>> ListAsync(CancellationToken cancellationToken)
    {
        var rooms = await db.Rooms.AsNoTracking().ToListAsync(cancellationToken);
        return rooms
            .OrderBy(r => r.Name, StringComparer.Ordinal)
            .Select(r => new RoomDto(r.RoomId, r.Name, r.Capacity, r.Equipment))
            .ToList();
    }

    public async Task<RoomDto?> FindAsync(string roomId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roomId);
        var room = await db.Rooms.AsNoTracking().SingleOrDefaultAsync(r => r.RoomId == roomId, cancellationToken);
        return room is null ? null : new RoomDto(room.RoomId, room.Name, room.Capacity, room.Equipment);
    }
}
