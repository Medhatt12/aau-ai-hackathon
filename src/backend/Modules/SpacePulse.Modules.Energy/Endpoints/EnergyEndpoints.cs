using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Energy.Application;

namespace SpacePulse.Modules.Energy.Endpoints;

/// <summary>E1/E2 (rest-api-v1 v1.2, feat-007-008 design §7.2): GET only, read budget; aggregates only (no booking/user data).</summary>
internal static class EnergyEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/v1").WithTags("Energy");

        // E1: FacilityManager only (BR-002 v2) — Employee → 403 auth.forbidden, anonymous → 401.
        api.MapGet("/sustainability/today", async (SustainabilityQuery query, CancellationToken ct) => Results.Ok(await query.GetTodayAsync(ct)))
            .RequireAuthorization(Policies.FacilityManager)
            .RequireRateLimiting(RateLimitPolicies.UserRead);

        // E2: any signed-in role (BR-014, US-020-AC9).
        api.MapGet("/settings/eco-timers", (EcoTimersQuery query) => Results.Ok(query.Get()))
            .RequireAuthorization(Policies.Employee)
            .RequireRateLimiting(RateLimitPolicies.UserRead);
    }
}
