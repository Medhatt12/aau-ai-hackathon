using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>SEC-01 / SEC-02: misconfigured secrets or proxy trust must stop the host before it serves requests.</summary>
public sealed class StartupValidationTests
{
    [Theory]
    [InlineData("short-pw")]
    [InlineData("changeme")]
    [InlineData("CHANGE_ME")]
    [InlineData("<set-me>")]
    [InlineData("password")]
    [InlineData("example")]
    public void Host_fails_to_start_when_a_demo_user_password_is_weak_or_placeholder(string password)
    {
        var error = StartExpectingFailure(("SpacePulse:DemoUsers:1:Password", password));

        Assert.Contains("SpacePulse:DemoUsers:1:Password", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(password, error.Message.Replace("SpacePulse:DemoUsers:1:Password", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.DoesNotContain(SpacePulseApiFactory.Ben.Email, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("tooshort")]
    [InlineData("changeme")]
    public void Host_fails_to_start_when_mqtt_is_enabled_with_username_and_weak_password(string password)
    {
        var error = StartExpectingFailure(
            ("SpacePulse:Mqtt:Enabled", "true"),
            ("SpacePulse:Mqtt:Username", "spacepulse-backend"),
            ("SpacePulse:Mqtt:Password", password));

        Assert.Contains("SpacePulse:Mqtt:Password", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Host_fails_to_start_when_forwarded_headers_are_trusted_without_known_proxy_networks()
    {
        var error = StartExpectingFailure(("SpacePulse:Security:TrustForwardedHeaders", "true"));

        Assert.Contains("SpacePulse:Security:KnownProxyNetworks", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Host_fails_to_start_when_a_known_proxy_network_is_not_a_cidr()
    {
        var error = StartExpectingFailure(
            ("SpacePulse:Security:TrustForwardedHeaders", "true"),
            ("SpacePulse:Security:KnownProxyNetworks:0", "not-a-network"));

        Assert.Contains("SpacePulse:Security:KnownProxyNetworks", error.Message, StringComparison.Ordinal);
    }

    private static OptionsValidationException StartExpectingFailure(params (string Key, string Value)[] settings)
    {
        // WebApplicationFactory occasionally surfaces a failed start as ObjectDisposedException (DeferredHost race);
        // retry a few times to observe the real cause. Every attempt must fail to start.
        Exception? last = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var factory = new SpacePulseApiFactory();
            using var configured = factory.WithWebHostBuilder(builder =>
            {
                foreach (var (key, value) in settings)
                {
                    builder.UseSetting(key, value);
                }
            });

            last = Assert.ThrowsAny<Exception>(() => configured.CreateClient());
            if (FindValidationException(last) is { } validation)
            {
                return validation;
            }
        }

        throw new Xunit.Sdk.XunitException($"Expected OptionsValidationException, got {last}");
    }

    private static OptionsValidationException? FindValidationException(Exception? exception) => exception switch
    {
        null => null,
        OptionsValidationException validation => validation,
        AggregateException aggregate => aggregate.InnerExceptions.Select(FindValidationException).FirstOrDefault(e => e is not null),
        _ => FindValidationException(exception.InnerException),
    };
}
