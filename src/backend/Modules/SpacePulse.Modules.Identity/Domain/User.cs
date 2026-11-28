namespace SpacePulse.Modules.Identity.Domain;

/// <summary>Seeded demo user (ADR-0007). Email is stored normalised (trimmed, lower-case).</summary>
internal sealed class User
{
    public Guid Id { get; set; }

    public Guid OrganizationId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}

/// <summary>Server-side session; deleting the row revokes every cookie that carries its id.</summary>
internal sealed class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset CreatedAtUtc { get; set; }
}
