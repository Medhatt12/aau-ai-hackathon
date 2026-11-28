using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Occupancy.Domain;

namespace SpacePulse.Modules.Occupancy.Infrastructure;

/// <summary>
/// Occupancy persistence (table prefix <c>occupancy_</c>, history table <c>__occupancy_migrations</c>; design §2.1).
/// Sensitive-data logging is never enabled for this context.
/// </summary>
internal sealed class OccupancyDbContext(DbContextOptions<OccupancyDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__occupancy_migrations";
    public const string EventsTable = "occupancy_events";

    public DbSet<OccupancyEvent> Events => Set<OccupancyEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OccupancyEvent>(e =>
        {
            e.ToTable(EventsTable);
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedOnAdd();
            e.Property(x => x.RoomId).HasMaxLength(32).IsRequired();
            e.Property(x => x.DeviceId).HasMaxLength(48).IsRequired();
            e.Property(x => x.BootId).IsRequired();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.EvidenceClass).HasMaxLength(16).IsRequired();
            e.Property(x => x.RejectReason).HasMaxLength(16);
            e.HasIndex(x => new { x.RoomId, x.ReceivedAtUtc, x.Id }).HasDatabaseName("IX_occupancy_events_RoomId_ReceivedAtUtc_Id");
            e.HasIndex(x => x.ReceivedAtUtc).HasDatabaseName("IX_occupancy_events_ReceivedAtUtc");
        });
    }
}

/// <summary>Design-time factory for <c>dotnet ef migrations add</c> (no host required).</summary>
internal sealed class OccupancyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<OccupancyDbContext>
{
    public OccupancyDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<OccupancyDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, OccupancyDbContext.MigrationsHistoryTable);
        return new OccupancyDbContext(builder.Options);
    }
}
