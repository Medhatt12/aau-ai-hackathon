using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>SEC-02: X-Forwarded-For is honoured only from configured proxy networks (login rate-limit partitioning).</summary>
public sealed class ForwardedHeadersTests
{
    private const string ProxyNetwork = "10.89.10.0/24";
    private const string TrustedProxyIp = "10.89.10.2";
    private const string UntrustedPeerIp = "198.51.100.7";

    [Fact]
    public async Task Different_forwarded_clients_behind_a_trusted_proxy_get_separate_rate_limit_buckets()
    {
        using var factory = new SpacePulseApiFactory();
        using var trusted = CreateTrustingFactory(factory);
        using var client = CreateClient(trusted, TrustedProxyIp);

        for (var i = 0; i < 5; i++)
        {
            using var attempt = await LoginAsync(client, "203.0.113.10", "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        using var limited = await LoginAsync(client, "203.0.113.10");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);

        // Same proxy peer, different forwarded client → own bucket.
        using var other = await LoginAsync(client, "203.0.113.11");
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task Forwarded_header_from_an_untrusted_peer_is_ignored_and_shares_the_peer_bucket()
    {
        using var factory = new SpacePulseApiFactory();
        using var trusted = CreateTrustingFactory(factory);
        using var client = CreateClient(trusted, UntrustedPeerIp);

        for (var i = 0; i < 5; i++)
        {
            using var attempt = await LoginAsync(client, $"203.0.113.{20 + i}", "wrong-password");
            Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        }

        // Spoofed fresh X-Forwarded-For does not escape the limit.
        using var limited = await LoginAsync(client, "203.0.113.99");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static WebApplicationFactory<Program> CreateTrustingFactory(SpacePulseApiFactory factory) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SpacePulse:Security:TrustForwardedHeaders", "true");
            builder.UseSetting("SpacePulse:Security:KnownProxyNetworks:0", ProxyNetwork);
        });

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory, string peerIp)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });
        client.DefaultRequestHeaders.Add(SpacePulseApiFactory.TestClientIpHeader, peerIp);
        return client;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string forwardedFor, string? password = null)
    {
        var user = SpacePulseApiFactory.Emma;
        var request = HttpTestExtensions.JsonPost("/api/v1/auth/login", new { email = user.Email, password = password ?? user.Password });
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
