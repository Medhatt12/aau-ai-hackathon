using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SpacePulse.Modules.Identity.Contracts;
using SpacePulse.Modules.Identity.Domain;
using SpacePulse.Modules.Identity.Infrastructure;

namespace SpacePulse.Modules.Identity.Application;

/// <summary>Credential check and server-side session lifecycle (ADR-0007, US-002).</summary>
internal sealed class AuthService(IdentityDbContext db, IPasswordHasher<User> hasher, TimeProvider timeProvider) : IUserSessionValidator
{
    /// <summary>SEC-05: absolute session lifetime (independent of cookie sliding renewal).</summary>
    public static readonly TimeSpan AbsoluteSessionLifetime = TimeSpan.FromHours(8);

    // Used to spend comparable time on unknown e-mails so response timing does not reveal which field was wrong.
    private static readonly User DummyUser = new() { Id = Guid.Empty };
    private static string? dummyHash;

    public async Task<User?> ValidateCredentialsAsync(string email, string password, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(email);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == normalized, cancellationToken);
        if (user is null)
        {
            dummyHash ??= hasher.HashPassword(DummyUser, "spacepulse-dummy-password");
            hasher.VerifyHashedPassword(DummyUser, dummyHash, password);
            return null;
        }

        var result = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result is PasswordVerificationResult.Failed ? null : user;
    }

    public async Task<Guid> CreateSessionAsync(Guid userId, CancellationToken cancellationToken)
    {
        var session = new UserSession { Id = Guid.NewGuid(), UserId = userId, CreatedAtUtc = timeProvider.GetUtcNow() };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        return session.Id;
    }

    public Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        db.Sessions.Where(s => s.Id == sessionId).ExecuteDeleteAsync(cancellationToken);

    /// <summary>US-002-AC5 + SEC-05: the session must exist and be younger than <see cref="AbsoluteSessionLifetime"/>; expired ones are purged.</summary>
    public async Task<bool> IsActiveAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        var session = await db.Sessions.AsNoTracking()
            .Where(s => s.Id == sessionId && s.UserId == userId)
            .Select(s => new { s.CreatedAtUtc })
            .SingleOrDefaultAsync(cancellationToken);
        if (session is null)
        {
            return false;
        }

        if (session.CreatedAtUtc > timeProvider.GetUtcNow() - AbsoluteSessionLifetime)
        {
            return true;
        }

        await RevokeSessionAsync(sessionId, cancellationToken);
        return false;
    }

    /// <summary>Deletes every session whose absolute lifetime has elapsed; returns the number removed.</summary>
    public Task<int> PurgeExpiredSessionsAsync(CancellationToken cancellationToken)
    {
        var cutoff = timeProvider.GetUtcNow() - AbsoluteSessionLifetime;
        return db.Sessions.Where(s => s.CreatedAtUtc <= cutoff).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<MeResponse?> GetMeAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? null : new MeResponse(user.Id, user.DisplayName, user.Role);
    }
}
