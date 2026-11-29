namespace SpacePulse.BuildingBlocks.Modules;

/// <summary>
/// Startup work of a module (apply migrations, idempotent seed, warm caches).
/// The host runs all initializers in ascending <see cref="Order"/> before it starts serving
/// (guidelines §2: Identity → Rooms → DeviceIntegration → …).
/// </summary>
public interface IModuleInitializer
{
    int Order { get; }

    string ModuleName { get; }

    Task InitializeAsync(CancellationToken cancellationToken);
}

public static class ModuleOrder
{
    public const int Identity = 10;
    public const int Rooms = 20;
    public const int DeviceIntegration = 30;
    public const int Occupancy = 40;
    public const int Bookings = 50;

    /// <summary>60 is reserved for Rewards (FEAT-006).</summary>
    public const int Energy = 70;
}
