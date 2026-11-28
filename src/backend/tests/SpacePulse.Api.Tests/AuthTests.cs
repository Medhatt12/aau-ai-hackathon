using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>US-002-AC1/AC2/AC3/AC4/AC5 (ADR-0007).</summary>
public sealed class AuthTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_with_valid_credentials_returns_me_and_secure_host_cookie()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.LoginAsync(SpacePulseApiFactory.Emma);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.ReadJsonAsync();
        Assert.True(Guid.TryParse(me.GetProperty("userId").GetString(), out _));
        Assert.Equal("Emma", me.GetProperty("displayName").GetString());
        Assert.Equal("Employee", me.GetProperty("role").GetString());

        var setCookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("__Host-spacepulse=", setCookie, StringComparison.Ordinal);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", setCookie, StringComparison.OrdinalIgnoreCase);

        using var meResponse = await client.GetAsync("/api/v1/auth/me", Ct);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        Assert.Equal("Emma", (await meResponse.ReadJsonAsync()).GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401_invalid_credentials_without_cookie()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.LoginAsync(SpacePulseApiFactory.Emma, "wrong-password");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var problem = await response.ReadJsonAsync();
        Assert.Equal("auth.invalid-credentials", problem.GetProperty("code").GetString());
        Assert.Equal("Invalid sign-in", problem.GetProperty("detail").GetString());
        Assert.Equal(401, problem.GetProperty("status").GetInt32());
        Assert.True(problem.TryGetProperty("traceId", out _));

        using var me = await client.GetAsync("/api/v1/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_same_problem_as_wrong_password()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.SendAsync(
            HttpTestExtensions.JsonPost("/api/v1/auth/login", new { email = "nobody@spacepulse.local", password = "x" }), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var problem = await response.ReadJsonAsync();
        Assert.Equal("auth.invalid-credentials", problem.GetProperty("code").GetString());
        Assert.Equal("Invalid sign-in", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Login_with_malformed_json_returns_400_validation_failed()
    {
        using var client = factory.CreateApiClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = HttpTestExtensions.RawJson("{\"email\":") };
        request.Headers.Add("Origin", SpacePulseApiFactory.Origin);

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation.failed", await response.ReadProblemCodeAsync());
    }

    [Theory]
    [InlineData("/api/v1/auth/me")]
    [InlineData("/api/v1/rooms")]
    [InlineData("/api/v1/devices")]
    public async Task Without_session_api_returns_401_auth_required(string path)
    {
        using var client = factory.CreateApiClient();

        using var response = await client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.required", await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Logout_without_session_returns_401()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.LogoutAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("auth.required", await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task Employee_gets_403_on_device_list_without_data()
    {
        using var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(SpacePulseApiFactory.Emma);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await client.GetAsync("/api/v1/devices", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("\"auth.forbidden\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sim-", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Logout_revokes_session_server_side_and_replayed_cookie_gets_401()
    {
        using var client = factory.CreateApiClient(handleCookies: false);
        using var login = await client.LoginAsync(SpacePulseApiFactory.Ben);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        using (var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me"))
        {
            me.Headers.Add("Cookie", cookie);
            using var ok = await client.SendAsync(me, Ct);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using (var logout = HttpTestExtensions.JsonPost("/api/v1/auth/logout", new { }))
        {
            logout.Headers.Add("Cookie", cookie);
            using var loggedOut = await client.SendAsync(logout, Ct);
            Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
        }

        // Replay the old (still cryptographically valid) cookie: the server-side session is gone.
        using var replay = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        replay.Headers.Add("Cookie", cookie);
        using var replayed = await client.SendAsync(replay, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
        Assert.Equal("auth.required", await replayed.ReadProblemCodeAsync());
    }
}
