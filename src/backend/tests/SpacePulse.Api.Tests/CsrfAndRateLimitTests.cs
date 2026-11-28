using System.Net;
using System.Net.Http.Json;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>ADR-0007 F-03 CSRF filter and login rate limit.</summary>
public sealed class CsrfAndRateLimitTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/v1/auth/login", null)]
    [InlineData("/api/v1/auth/login", "text/plain")]
    [InlineData("/api/v1/auth/login", "application/x-www-form-urlencoded")]
    [InlineData("/api/v1/auth/logout", null)]
    [InlineData("/api/v1/auth/logout", "text/plain")]
    public async Task State_changing_request_without_json_content_type_returns_415(string path, string? contentType)
    {
        using var client = factory.CreateApiClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Origin", SpacePulseApiFactory.Origin);
        if (contentType is not null)
        {
            request.Content = new StringContent("{}", System.Text.Encoding.UTF8, contentType);
        }

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("request.json-required", await response.ReadProblemCodeAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("/api/v1/auth/login", "https://evil.example")]
    [InlineData("/api/v1/auth/login", null)]
    [InlineData("/api/v1/auth/login", "https://localhost/")]
    [InlineData("/api/v1/auth/logout", "http://localhost")]
    [InlineData("/api/v1/auth/logout", null)]
    public async Task State_changing_request_with_foreign_or_missing_origin_returns_403(string path, string? origin)
    {
        using var client = factory.CreateApiClient();
        var body = path.EndsWith("login", StringComparison.Ordinal)
            ? (object)new { email = SpacePulseApiFactory.Felix.Email, password = SpacePulseApiFactory.Felix.Password }
            : new { };

        using var response = await client.SendAsync(HttpTestExtensions.JsonPost(path, body, origin), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("request.origin-invalid", await response.ReadProblemCodeAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Json_content_type_with_charset_is_accepted()
    {
        using var client = factory.CreateApiClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = SpacePulseApiFactory.Felix.Email, password = SpacePulseApiFactory.Felix.Password }),
        };
        request.Content.Headers.ContentType!.CharSet = "utf-8";
        request.Headers.Add("Origin", SpacePulseApiFactory.Origin);

        using var response = await client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Sixth_login_attempt_within_a_minute_from_same_ip_returns_429_with_retry_after()
    {
        using var client = factory.CreateApiClient();
        for (var i = 0; i < 5; i++)
        {
            using var attempt = await client.LoginAsync(SpacePulseApiFactory.Emma, "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        using var limited = await client.LoginAsync(SpacePulseApiFactory.Emma);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("auth.rate-limited", await limited.ReadProblemCodeAsync());
        Assert.True(limited.Headers.TryGetValues("Retry-After", out var retryAfter));
        Assert.InRange(int.Parse(retryAfter.Single(), System.Globalization.CultureInfo.InvariantCulture), 1, 60);
        Assert.False(limited.Headers.Contains("Set-Cookie"));

        // Other clients (other IPs) are not affected; GET endpoints are not rate limited.
        using var other = factory.CreateApiClient();
        using var otherLogin = await other.LoginAsync(SpacePulseApiFactory.Emma);
        Assert.Equal(HttpStatusCode.OK, otherLogin.StatusCode);
    }
}
