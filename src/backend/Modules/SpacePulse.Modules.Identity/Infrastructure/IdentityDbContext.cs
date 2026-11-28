using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Identity.Domain;

namespace SpacePulse.Modules.Identity.Infrastructure;

/// <summary>Identity module persistence (table prefix <c>identity_</c>, history table <c>__identity_migrations</c>).</summary>
internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__identity_migrations";

    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> Sessions => Set<UserSession>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("identity_users");
            user.HasKey(u => u.Id);
            user.Property(u => u.Email).HasMaxLength(254).IsRequired();
            user.HasIndex(u => u.Email).IsUnique();
            user.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            user.Property(u => u.Role).HasMaxLength(32).IsRequired();
            user.Property(u => u.PasswordHash).HasMaxLength(512).IsRequired();
        });

        modelBuilder.Entity<UserSession>(session =>
        {
            session.ToTable("identity_sessions");
            session.HasKey(s => s.Id);
            session.HasIndex(s => s.UserId);
            session.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>Design-time factory for <c>dotnet ef migrations add</c> (no host required).</summary>
internal sealed class IdentityDbContextDesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<IdentityDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, IdentityDbContext.MigrationsHistoryTable);
        return new IdentityDbContext(builder.Options);
    }
}
