using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.DeviceIntegration.Domain;

namespace SpacePulse.Modules.DeviceIntegration.Infrastructure;

/// <summary>DeviceIntegration persistence (table prefix <c>device_</c>, history table <c>__device_migrations</c>).</summary>
internal sealed class DeviceIntegrationDbContext(DbContextOptions<DeviceIntegrationDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__device_migrations";

    public DbSet<RegisteredDevice> Devices => Set<RegisteredDevice>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RegisteredDevice>(device =>
        {
            device.ToTable("device_devices");
            device.HasKey(d => d.DeviceId);
            device.Property(d => d.DeviceId).HasMaxLength(48);
            device.Property(d => d.RoomId).HasMaxLength(32).IsRequired();
            device.Property(d => d.EvidenceClass).HasMaxLength(16).IsRequired();
            device.Ignore(d => d.ExpectedSource);
            device.HasIndex(d => d.RoomId);
        });
    }
}

internal sealed class DeviceIntegrationDbContextDesignTimeFactory : IDesignTimeDbContextFactory<DeviceIntegrationDbContext>
{
    public DeviceIntegrationDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<DeviceIntegrationDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, DeviceIntegrationDbContext.MigrationsHistoryTable);
        return new DeviceIntegrationDbContext(builder.Options);
    }
}
