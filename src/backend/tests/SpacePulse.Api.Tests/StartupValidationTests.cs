using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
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

    [Theory]
    [InlineData("SpacePulse:Organization:TimeZone", "Mars/Olympus_Mons", "SpacePulse:Organization:TimeZone")]
    [InlineData("SpacePulse:Organization:TimeZone", "", "SpacePulse:Organization:TimeZone")]
    [InlineData("SpacePulse:Bookings:BookableFrom", "7am", "SpacePulse:Bookings:BookableFrom")]
    [InlineData("SpacePulse:Bookings:BookableTo", "06:00", "SpacePulse:Bookings:BookableFrom must be before BookableTo")]
    [InlineData("SpacePulse:Bookings:BookableTo", "21:50", "15-minute boundaries")]
    [InlineData("SpacePulse:Timers:CheckInLeadSeconds", "0", "CheckInLeadSeconds")]
    [InlineData("SpacePulse:Timers:GracePeriodSeconds", "3601", "GracePeriodSeconds")]
    [InlineData("SpacePulse:Security:UserWritePermitsPerMinute", "0", "SpacePulse:Security:UserWritePermitsPerMinute")]
    [InlineData("SpacePulse:Timers:EcoVacantDelaySeconds", "29", "EcoVacantDelaySeconds")]
    [InlineData("SpacePulse:Timers:EcoMinIntervalSeconds", "3601", "EcoMinIntervalSeconds")]
    [InlineData("SpacePulse:Timers:EcoLookaheadSeconds", "59", "EcoLookaheadSeconds")]
    [InlineData("SpacePulse:Energy:TickIntervalSeconds", "6", "TickIntervalSeconds")]
    [InlineData("SpacePulse:Energy:PowerDeltaKw", "0", "PowerDeltaKw")]
    [InlineData("SpacePulse:Energy:EmissionFactorKgPerKwh", "2.5", "EmissionFactorKgPerKwh")]
    [InlineData("SpacePulse:Energy:RoomPowerDeltaKw:orion", "101", "RoomPowerDeltaKw")]
    public void Host_fails_to_start_when_booking_options_are_invalid(string key, string value, string expectedFragment)
    {
        var error = StartExpectingFailure((key, value));

        Assert.Contains(expectedFragment, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Host_starts_and_runs_startup_validation_when_configuration_is_valid()
    {
        var probe = new StartupValidationProbe();
        using var factory = new SpacePulseApiFactory();
        using var configured = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(probe.Install));

        using var client = configured.CreateClient();

        Assert.True(probe.ValidateCalls > 0);
        Assert.Null(probe.Failure);
    }

    [Fact]
    public void Startup_Grace29_Fails()
    {
        // OT-11 / SR-REL-07 (ARCH-DEC-ITER02-23): grace below 30 s would release seconds after creation.
        var error = StartExpectingFailure(("SpacePulse:Timers:GracePeriodSeconds", "29"));

        Assert.Contains("GracePeriodSeconds", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("121")]
    [InlineData("14")]
    public void Startup_Stale121_Fails(string value)
    {
        // OT-11 / SR-REL-07: a large stale threshold would let one Vacant message cover a whole window (fail-open).
        var error = StartExpectingFailure(("SpacePulse:Timers:StaleThresholdSeconds", value));

        Assert.Contains("StaleThresholdSeconds", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("30", "120")]
    [InlineData("3600", "15")]
    public void Startup_range_boundaries_for_grace_and_stale_threshold_start(string grace, string stale)
    {
        var probe = new StartupValidationProbe();
        using var factory = new SpacePulseApiFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SpacePulse:Timers:GracePeriodSeconds", grace);
            builder.UseSetting("SpacePulse:Timers:StaleThresholdSeconds", stale);
            builder.ConfigureTestServices(probe.Install);
        });

        using var client = configured.CreateClient();

        Assert.True(probe.ValidateCalls > 0);
        Assert.Null(probe.Failure);
    }

    private static OptionsValidationException StartExpectingFailure(params (string Key, string Value)[] settings)
    {
        // DEF-006: Program runs on WebApplicationFactory's entry-point thread; when app.RunAsync() fails it disposes the host,
        // so DeferredHost.StartAsync on this thread may report ObjectDisposedException instead of the cause. The probe records
        // the exception thrown by the host's real startup validator (ValidateOnStart) before that disposal → no retries needed.
        var probe = new StartupValidationProbe();
        using var factory = new SpacePulseApiFactory();
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(probe.Install);
        });

        // The host must refuse to start ...
        var startError = Assert.ThrowsAny<Exception>(() => configured.CreateClient());

        // ... because startup options validation failed (not for any other reason).
        Assert.True(probe.ValidateCalls > 0, $"Host failed before running startup validation: {startError}");
        var validation = probe.Failure
            ?? throw new Xunit.Sdk.XunitException($"Startup validation passed; host failed for another reason: {startError}");
        Assert.True(
            StartupValidationProbe.Find(startError) is not null || startError is ObjectDisposedException,
            $"Unexpected host start error: {startError}");
        return validation;
    }
}
