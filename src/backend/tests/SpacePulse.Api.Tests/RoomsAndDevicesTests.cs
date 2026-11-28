using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>R1 (US-002-AC1) and D1 (US-002-AC4, US-001-AC3 shape).</summary>
public sealed class RoomsAndDevicesTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rooms_returns_the_seven_seeded_rooms()
    {
        using var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(SpacePulseApiFactory.Emma);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await client.GetAsync("/api/v1/rooms", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var rooms = (await response.ReadJsonAsync()).EnumerateArray().ToList();
        Assert.Equal(7, rooms.Count);
        Assert.Equal(
            ["atlas", "cygnus", "lyra", "nova", "orion", "polaris", "vega"],
            rooms.Select(r => r.GetProperty("roomId").GetString()!).Order(StringComparer.Ordinal).ToArray());
        var orion = rooms.Single(r => r.GetProperty("roomId").GetString() == "orion");
        Assert.Equal("Orion", orion.GetProperty("name").GetString());
        Assert.Equal(6, orion.GetProperty("capacity").GetInt32());
        Assert.Equal(["display"], orion.GetProperty("equipment").EnumerateArray().Select(e => e.GetString()!).ToArray());
        var vega = rooms.Single(r => r.GetProperty("roomId").GetString() == "vega");
        Assert.Empty(vega.GetProperty("equipment").EnumerateArray());
    }

    [Fact]
    public async Task Facility_manager_gets_six_simulated_devices_sorted_with_unknown_connection()
    {
        using var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(SpacePulseApiFactory.Felix);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using var response = await client.GetAsync("/api/v1/devices", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var devices = (await response.ReadJsonAsync()).EnumerateArray().ToList();
        Assert.Equal(6, devices.Count);
        Assert.Equal(
            ["sim-cygnus-01", "sim-lyra-01", "sim-nova-01", "sim-orion-01", "sim-polaris-01", "sim-vega-01"],
            devices.Select(d => d.GetProperty("deviceId").GetString()!).ToArray());
        Assert.All(devices, d =>
        {
            Assert.Equal("SIMULATED", d.GetProperty("evidenceClass").GetString());
            Assert.Equal("Unknown", d.GetProperty("connection").GetString());
            Assert.False(d.TryGetProperty("lastSeenUtc", out _));
            Assert.False(d.TryGetProperty("softwareVersion", out _));
        });
        Assert.DoesNotContain(devices, d => d.GetProperty("roomId").GetString() == "atlas");
    }
}
