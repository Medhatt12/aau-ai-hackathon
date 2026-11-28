using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>SEC-07: unhandled exceptions become a generic rest-api-v1 §3 problem (no type, message, path or stack).</summary>
public sealed class ErrorHandlingTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unhandled_exception_returns_generic_500_problem_without_internals()
    {
        using var client = factory.CreateApiClient();
        using (var login = await client.LoginAsync(SpacePulseApiFactory.Felix))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using var response = await client.GetAsync(SpacePulseApiFactory.ThrowingPath, Ct);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("server.error", await response.ReadProblemCodeAsync());
        var body = await response.Content.ReadAsStringAsync(Ct);
        var problem = await response.ReadJsonAsync();
        Assert.Equal("An unexpected error occurred", problem.GetProperty("detail").GetString());
        Assert.Equal(500, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));
        foreach (var leak in new[] { "test-secret-detail", "InvalidOperationException", "secret\\\\path", "File.cs", "stack", " at ", "exception" })
        {
            Assert.DoesNotContain(leak, body, StringComparison.OrdinalIgnoreCase);
        }
    }
}
