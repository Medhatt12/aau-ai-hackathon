namespace SpacePulse.Modules.Identity.Contracts;

/// <summary><c>Me</c> resource (rest-api-v1 §2).</summary>
public sealed record MeResponse(Guid UserId, string DisplayName, string Role);

/// <summary>Login request body for A1 <c>POST /api/v1/auth/login</c>.</summary>
public sealed record LoginRequest(string? Email, string? Password);

/// <summary>
/// Server-side session check used by the host cookie handler (OnValidatePrincipal): a cookie is only valid while
/// its session id exists (logout revokes it — US-002-AC5).
/// </summary>
public interface IUserSessionValidator
{
    Task<bool> IsActiveAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Display names of users for views that may show them (BR-009: booker and FacilityManager only).
/// Callers must never log the returned names (SEC-REQ-21).
/// </summary>
public interface IUserDirectory
{
    /// <summary>Returns the display name for every known id; unknown ids are absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetDisplayNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
