using System.Globalization;
using System.Security.Claims;

namespace SpacePulse.BuildingBlocks.Security;

public static class ClaimsPrincipalExtensions
{
    public static Guid? GetUserId(this ClaimsPrincipal principal) => ReadGuid(principal, SpacePulseClaimTypes.UserId);

    public static Guid? GetSessionId(this ClaimsPrincipal principal) => ReadGuid(principal, SpacePulseClaimTypes.SessionId);

    public static ClaimsPrincipal CreatePrincipal(Guid userId, string role, Guid sessionId)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(SpacePulseClaimTypes.UserId, userId.ToString("D", CultureInfo.InvariantCulture)),
                new Claim(SpacePulseClaimTypes.Role, role),
                new Claim(SpacePulseClaimTypes.SessionId, sessionId.ToString("D", CultureInfo.InvariantCulture)),
            ],
            SpacePulseAuthentication.Scheme,
            SpacePulseClaimTypes.UserId,
            SpacePulseClaimTypes.Role);
        return new ClaimsPrincipal(identity);
    }

    private static Guid? ReadGuid(ClaimsPrincipal principal, string claimType)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var value = principal.FindFirst(claimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
