namespace SpacePulse.Modules.Rooms.Domain;

internal sealed class Room
{
    public string RoomId { get; set; } = string.Empty;

    public Guid OrganizationId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int Capacity { get; set; }

    /// <summary>Lower-case kebab-case equipment tags (seed-data.md §2).</summary>
    public List<string> Equipment { get; set; } = [];
}

/// <summary>Canonical rooms from docs/architecture/seed-data.md §2 (7 rooms; Atlas has no device).</summary>
internal static class RoomSeed
{
    public static IReadOnlyList<Room> Create() =>
    [
        new() { RoomId = "orion", Name = "Orion", Capacity = 6, Equipment = ["display"] },
        new() { RoomId = "vega", Name = "Vega", Capacity = 4, Equipment = [] },
        new() { RoomId = "lyra", Name = "Lyra", Capacity = 12, Equipment = ["display", "video-conference"] },
        new() { RoomId = "nova", Name = "Nova", Capacity = 2, Equipment = [] },
        new() { RoomId = "polaris", Name = "Polaris", Capacity = 8, Equipment = ["display", "whiteboard"] },
        new() { RoomId = "cygnus", Name = "Cygnus", Capacity = 10, Equipment = ["display", "video-conference", "whiteboard"] },
        new() { RoomId = "atlas", Name = "Atlas", Capacity = 4, Equipment = ["whiteboard"] },
    ];
}
