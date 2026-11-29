using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>SR-BKG-04 / SEC-REQ-06: every API route is in the matrix (enumerated from the endpoint data source, fail-closed) and requires a session.</summary>
public sealed class EndpointAuthorizationMatrixTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private const string Anonymous = "anonymous";
    private const string SignedIn = "signed-in";
    private const string FacilityManager = "facility-manager";

    /// <summary>The authorization matrix (rest-api-v1 §1). A new route must be added here or the test fails.</summary>
    private static readonly Dictionary<string, string> Matrix = new(StringComparer.Ordinal)
    {
        ["POST /api/v1/auth/login"] = Anonymous,
        ["POST /api/v1/auth/logout"] = SignedIn,
        ["GET /api/v1/auth/me"] = SignedIn,
        ["GET /api/v1/rooms"] = SignedIn,
        ["GET /api/v1/devices"] = FacilityManager,
        ["GET /api/v1/rooms/availability"] = SignedIn,
        ["GET /api/v1/rooms/{roomId}/schedule"] = SignedIn,
        ["POST /api/v1/bookings"] = SignedIn,
        ["GET /api/v1/bookings/mine"] = SignedIn,
        ["GET /api/v1/bookings/{id}"] = SignedIn,
        ["POST /api/v1/bookings/{id}/cancel"] = SignedIn,
        ["POST /api/v1/bookings/{id}/check-in"] = SignedIn,
        ["GET /api/v1/settings/timers"] = SignedIn,
        ["GET /api/v1/rooms/status"] = SignedIn,

        // v1.2 (FEAT-007/008): E1 FacilityManager only, E2 any signed-in role.
        ["GET /api/v1/sustainability/today"] = FacilityManager,
        ["GET /api/v1/settings/eco-timers"] = SignedIn,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void AllApiRoutes_AreListed_and_only_login_allows_anonymous()
    {
        _ = factory.Server;
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["*"])
                .Select(m => (Key: $"{m} {e.RoutePattern.RawText}", Endpoint: e)))
            .ToList();

        Assert.Equal(Matrix.Keys.Order(StringComparer.Ordinal), endpoints.Select(e => e.Key).Order(StringComparer.Ordinal));
        foreach (var (key, endpoint) in endpoints)
        {
            var allowsAnonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            Assert.True(allowsAnonymous == (Matrix[key] == Anonymous), $"{key}: anonymous access mismatch");
        }
    }

    [Fact]
    public void SR_BKG_15_no_get_endpoint_receives_a_write_use_case()
    {
        _ = factory.Server;
        var getEndpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .Select(e => (Route: e.RoutePattern.RawText, Handler: e.Metadata.GetMetadata<System.Reflection.MethodInfo>()))
            .ToList();
        var offenders = getEndpoints
            .Where(e => e.Handler?.GetParameters().Any(p => p.ParameterType.Name.EndsWith("Commands", StringComparison.Ordinal)) == true)
            .Select(e => e.Route)
            .ToList();

        // The inspection is meaningful: booking GET handlers are discoverable and take the read use case.
        var details = getEndpoints.Single(e => e.Route == "/api/v1/bookings/{id}");
        Assert.Contains(details.Handler!.GetParameters(), p => p.ParameterType.Name == "BookingQueries");
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("GET", "/api/v1/rooms/availability?startUtc=2026-12-02T09:00:00.000Z&endUtc=2026-12-02T10:00:00.000Z&attendees=2")]
    [InlineData("GET", "/api/v1/rooms/orion/schedule?fromUtc=2026-12-02T00:00:00.000Z&toUtc=2026-12-03T00:00:00.000Z")]
    [InlineData("POST", "/api/v1/bookings")]
    [InlineData("GET", "/api/v1/bookings/mine")]
    [InlineData("GET", "/api/v1/bookings/6f9619ff-8b86-4d11-b42d-00c04fc964ff")]
    [InlineData("POST", "/api/v1/bookings/6f9619ff-8b86-4d11-b42d-00c04fc964ff/cancel")]
    [InlineData("POST", "/api/v1/bookings/6f9619ff-8b86-4d11-b42d-00c04fc964ff/check-in")]
    [InlineData("GET", "/api/v1/settings/timers")]
    [InlineData("GET", "/api/v1/rooms/status")]
    [InlineData("GET", "/api/v1/sustainability/today")]
    [InlineData("GET", "/api/v1/settings/eco-timers")]
    public async Task Anonymous_Returns401(string method, string path)
    {
        using var client = factory.CreateApiClient();
        using var request = method == "POST"
            ? HttpTestExtensions.JsonPost(path, new { roomId = "orion", startUtc = "2026-12-02T09:00:00.000Z", endUtc = "2026-12-02T10:00:00.000Z", attendees = 1 })
            : new HttpRequestMessage(HttpMethod.Get, path);

        using var response = await client.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.required");
    }
}
