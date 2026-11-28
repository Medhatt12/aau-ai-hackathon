using Microsoft.EntityFrameworkCore;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Bookings.Infrastructure;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// Applies Bookings migrations (no seed data: bookings are created by users only), then warms the presence check-in query
/// (runs inside the occupancy ingestion path, design §4.4) so the first Occupied message after a start does not pay EF
/// model/query compilation (US-008-AC1 ≤ 1 s).
/// </summary>
internal sealed class BookingsInitializer(BookingsDbContext db) : IModuleInitializer
{
    public int Order => ModuleOrder.Bookings;

    public string ModuleName => "Bookings";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        _ = await PresenceCheckInHandler.FindWindowHitsAsync(db, string.Empty, DateTimeOffset.UnixEpoch, cancellationToken);
    }
}
