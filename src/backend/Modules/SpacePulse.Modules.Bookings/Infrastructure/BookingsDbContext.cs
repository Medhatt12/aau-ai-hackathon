using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Domain;

namespace SpacePulse.Modules.Bookings.Infrastructure;

/// <summary>
/// Bookings persistence (table prefix <c>booking_</c>, history table <c>__booking_migrations</c>; feat-002 design §2).
/// Sensitive-data logging is never enabled for this context (SR-BKG-16).
/// </summary>
internal sealed class BookingsDbContext(DbContextOptions<BookingsDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__booking_migrations";
    public const string BookingsTable = "booking_bookings";
    public const string RoomSlotClaimsTable = "booking_room_slot_claims";
    public const string UserSlotClaimsTable = "booking_user_slot_claims";

    public DbSet<Booking> Bookings => Set<Booking>();

    public DbSet<RoomSlotClaim> RoomClaims => Set<RoomSlotClaim>();

    public DbSet<UserSlotClaim> UserClaims => Set<UserSlotClaim>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.UseUnixMillisecondsTimestamps();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Booking>(booking =>
        {
            booking.ToTable(BookingsTable);
            booking.HasKey(b => b.Id);
            booking.Property(b => b.RoomId).HasMaxLength(32).IsRequired();
            booking.Property(b => b.Title).HasMaxLength(BookingRules.TitleMaxLength);
            booking.Property(b => b.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            booking.Property(b => b.CancelledByRole).HasMaxLength(32);
            booking.Property(b => b.CancelReason).HasMaxLength(BookingRules.CancelReasonMaxLength);
            booking.Property(b => b.CheckInMethod).HasConversion<string>().HasMaxLength(16);
            booking.Property(b => b.GhostClassification).HasConversion<string>().HasMaxLength(16);
            booking.Property(b => b.GhostReasons).HasMaxLength(200);
            booking.Ignore(b => b.IsActiveInDatabase);
            booking.HasIndex(b => new { b.UserId, b.StartUtc });
            booking.HasIndex(b => new { b.RoomId, b.StartUtc });
            booking.HasIndex(b => b.EndUtc);
            booking.HasIndex(b => new { b.Status, b.GraceExpiresAtUtc }); // evaluator candidates (design §2.2)
        });

        modelBuilder.Entity<RoomSlotClaim>(claim =>
        {
            claim.ToTable(RoomSlotClaimsTable);
            claim.HasKey(c => new { c.RoomId, c.SlotStartUtc });
            claim.Property(c => c.RoomId).HasMaxLength(32);
            claim.HasIndex(c => new { c.SlotStartUtc, c.RoomId });
            claim.HasIndex(c => c.BookingId);
            claim.HasOne<Booking>().WithMany().HasForeignKey(c => c.BookingId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserSlotClaim>(claim =>
        {
            claim.ToTable(UserSlotClaimsTable);
            claim.HasKey(c => new { c.UserId, c.SlotStartUtc });
            claim.HasIndex(c => c.BookingId);
            claim.HasOne<Booking>().WithMany().HasForeignKey(c => c.BookingId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>Design-time factory for <c>dotnet ef migrations add</c> (no host required).</summary>
internal sealed class BookingsDbContextDesignTimeFactory : IDesignTimeDbContextFactory<BookingsDbContext>
{
    public BookingsDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<BookingsDbContext>();
        builder.UseModuleSqlite(SpacePulseDatabase.DefaultConnectionString, BookingsDbContext.MigrationsHistoryTable);
        return new BookingsDbContext(builder.Options);
    }
}
