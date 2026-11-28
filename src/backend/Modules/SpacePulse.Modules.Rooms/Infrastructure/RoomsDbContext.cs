using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Rooms.Domain;

namespace SpacePulse.Modules.Rooms.Infrastructure;

/// <summary>Rooms module persistence (table prefix <c>room_</c>, history table <c>__room_migrations</c>).</summary>
internal sealed class RoomsDbContext(DbContextOptions<RoomsDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__room_migrations";

    public DbSet<Room> Rooms => Set<Room>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Room>(room =>
        {
            room.ToTable("room_rooms");
            room.HasKey(r => r.RoomId);
            room.Property(r => r.RoomId).HasMaxLength(32);
            room.Property(r => r.Name).HasMaxLength(100).IsRequired();
            room.Property(r => r.Equipment)
                .HasConversion(
                    v => string.Join(',', v),
                    v => v.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(),
                    new ValueComparer<List<string>>(
                        (a, b) => a!.SequenceEqual(b!),
                        v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode(StringComparison.Ordinal))),
                        v => v.ToList()))
                .HasMaxLength(256)
                .IsRequired();
        });
    }
}

internal sealed class RoomsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<RoomsDbContext>
{
    public RoomsDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<RoomsDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, RoomsDbContext.MigrationsHistoryTable);
        return new RoomsDbContext(builder.Options);
    }
}
