using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Energy.Domain;

namespace SpacePulse.Modules.Energy.Infrastructure;

/// <summary>
/// Energy persistence (table prefix <c>energy_</c>, history table <c>__energy_migrations</c>; feat-007-008 design §3,
/// ARCH-DEC-ITER04-4). One table: the command log is the mode history. No personal data.
/// </summary>
internal sealed class EnergyDbContext(DbContextOptions<EnergyDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__energy_migrations";
    public const string ModeCommandsTable = "energy_mode_commands";

    public DbSet<ModeCommand> ModeCommands => Set<ModeCommand>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ModeCommand>(e =>
        {
            e.ToTable(ModeCommandsTable);
            e.HasKey(x => x.CommandId);
            e.Property(x => x.CommandId).ValueGeneratedNever();
            e.Property(x => x.RoomId).HasMaxLength(32).IsRequired();
            e.Property(x => x.DeviceId).HasMaxLength(48).IsRequired();
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(x => x.Trigger).HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(x => x.State).HasConversion<string>().HasMaxLength(16).IsRequired();
            e.Property(x => x.UnconfirmedReason).HasConversion<string>().HasMaxLength(24);
            e.Ignore(x => x.IsPending);
            e.Ignore(x => x.AttemptsExhausted);
            e.HasIndex(x => new { x.RoomId, x.DecidedAtUtc }).HasDatabaseName("IX_energy_mode_commands_RoomId_DecidedAtUtc");
            e.HasIndex(x => x.State).HasDatabaseName("IX_energy_mode_commands_State");
        });
    }
}

/// <summary>Design-time factory for <c>dotnet ef migrations add</c> (no host required).</summary>
internal sealed class EnergyDbContextDesignTimeFactory : IDesignTimeDbContextFactory<EnergyDbContext>
{
    public EnergyDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<EnergyDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, EnergyDbContext.MigrationsHistoryTable);
        return new EnergyDbContext(builder.Options);
    }
}
