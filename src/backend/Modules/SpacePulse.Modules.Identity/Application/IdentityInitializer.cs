using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.Modules.Identity.Domain;
using SpacePulse.Modules.Identity.Infrastructure;

namespace SpacePulse.Modules.Identity.Application;

/// <summary>
/// Applies Identity migrations, purges expired sessions (SEC-05) and reconciles the demo users with configuration
/// (idempotent, keyed by e-mail). SEC-04: users no longer configured are deleted together with their sessions;
/// a configured user whose password or role changes loses all existing sessions.
/// </summary>
internal sealed partial class IdentityInitializer(
    IdentityDbContext db,
    IOptions<DemoUsersOptions> options,
    IPasswordHasher<User> hasher,
    AuthService auth,
    ILogger<IdentityInitializer> logger) : IModuleInitializer
{
    public int Order => ModuleOrder.Identity;

    public string ModuleName => "Identity";

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await db.Database.MigrateAsync(cancellationToken);
        var purged = await auth.PurgeExpiredSessionsAsync(cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var configured = options.Value.Users;
        var existing = await db.Users.ToDictionaryAsync(u => u.Email, StringComparer.Ordinal, cancellationToken);
        var configuredEmails = configured.Select(u => User.NormalizeEmail(u.Email!)).ToHashSet(StringComparer.Ordinal);
        var revokeSessionsOf = new List<Guid>();
        var created = 0;
        foreach (var entry in configured)
        {
            var email = User.NormalizeEmail(entry.Email!);
            if (!existing.TryGetValue(email, out var user))
            {
                user = new User { Id = Guid.NewGuid(), OrganizationId = Organization.DefaultId, Email = email };
                user.PasswordHash = hasher.HashPassword(user, entry.Password!);
                db.Users.Add(user);
                created++;
            }
            else
            {
                var credentialsChanged = false;
                var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, entry.Password!);
                if (verification is not PasswordVerificationResult.Success)
                {
                    // Rehash-only upgrades keep sessions; a different password revokes them.
                    user.PasswordHash = hasher.HashPassword(user, entry.Password!);
                    credentialsChanged = verification is PasswordVerificationResult.Failed;
                }

                if (!string.Equals(user.Role, entry.Role, StringComparison.Ordinal))
                {
                    credentialsChanged = true;
                }

                if (credentialsChanged)
                {
                    revokeSessionsOf.Add(user.Id);
                }
            }

            user.DisplayName = entry.DisplayName!.Trim();
            user.Role = entry.Role!;
        }

        var removed = existing.Values.Where(u => !configuredEmails.Contains(u.Email)).ToList();
        revokeSessionsOf.AddRange(removed.Select(u => u.Id));
        db.Users.RemoveRange(removed);

        var revoked = revokeSessionsOf.Count == 0
            ? 0
            : await db.Sessions.Where(s => revokeSessionsOf.Contains(s.UserId)).ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogSeeded(logger, configured.Count, created, removed.Count, revoked, purged);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Identity seed applied: {ConfiguredCount} demo users configured, {CreatedCount} created, {RemovedCount} removed; {RevokedSessions} sessions revoked, {ExpiredSessions} expired sessions purged")]
    private static partial void LogSeeded(ILogger logger, int configuredCount, int createdCount, int removedCount, int revokedSessions, int expiredSessions);
}
