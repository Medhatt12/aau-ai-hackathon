namespace SpacePulse.BuildingBlocks.Security;

/// <summary>Role names (ADR-0007, BR-002).</summary>
public static class Roles
{
    public const string Employee = "Employee";
    public const string FacilityManager = "FacilityManager";

    public static readonly IReadOnlyList<string> All = [Employee, FacilityManager];
}

/// <summary>Authorization policy names registered by the host.</summary>
public static class Policies
{
    /// <summary>Any signed-in user.</summary>
    public const string Employee = "Employee";

    /// <summary>FacilityManager role only.</summary>
    public const string FacilityManager = "FacilityManager";
}

/// <summary>
/// Per-user rate-limiter policy names registered by the host (SR-BKG-11, partition = <c>userId</c> claim).
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>State-changing API calls (B1, B4; later B5/B6) — combined budget per user.</summary>
    public const string UserWrite = "user-write";

    /// <summary>Read API calls (R2, R3, B2, B3) — budget per user.</summary>
    public const string UserRead = "user-read";
}

/// <summary>Claim types issued in the session cookie (no names/emails in claims).</summary>
public static class SpacePulseClaimTypes
{
    public const string UserId = "sub";
    public const string Role = "role";
    public const string SessionId = "sid";
}
