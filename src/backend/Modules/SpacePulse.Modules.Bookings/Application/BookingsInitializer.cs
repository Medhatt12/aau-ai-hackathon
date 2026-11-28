using Microsoft.EntityFrameworkCore;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Bookings.Infrastructure;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>Applies Bookings migrations (no seed data: bookings are created by users only).</summary>
internal sealed class BookingsInitializer(BookingsDbContext db) : IModuleInitializer
{
    public int Order => ModuleOrder.Bookings;

    public string ModuleName => "Bookings";

    public Task InitializeAsync(CancellationToken cancellationToken) => db.Database.MigrateAsync(cancellationToken);
}
