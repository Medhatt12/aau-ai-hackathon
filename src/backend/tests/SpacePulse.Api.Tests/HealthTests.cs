using System.Net;
using System.Text.Json;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>US-001-AC2, rest-api-v1 §4.</summary>
public sealed class HealthTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_returns_plain_text_healthy_without_session()
    {
        using var client = factory.CreateApiClient();

        using var response = await client.GetAsync("/health/live", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Ready_reflects_mqtt_state_with_exact_json_shape()
    {
        using var client = factory.CreateApiClient();

        factory.Mqtt.IsConnectedAndSubscribed = false;
        using (var down = await client.GetAsync("/health/ready", Ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
            Assert.Equal("application/json", down.Content.Headers.ContentType?.MediaType);
            AssertReadyBody(await down.Content.ReadAsStringAsync(Ct), "Unhealthy", "Healthy", "Unhealthy");
        }

        factory.Mqtt.IsConnectedAndSubscribed = true;
        using var up = await client.GetAsync("/health/ready", Ct);
        Assert.Equal(HttpStatusCode.OK, up.StatusCode);
        AssertReadyBody(await up.Content.ReadAsStringAsync(Ct), "Healthy", "Healthy", "Healthy");
    }

    [Fact]
    public async Task Ready_returns_503_with_sqlite_unhealthy_when_the_database_is_unavailable()
    {
        using var isolated = new SpacePulseApiFactory();
        using var client = isolated.CreateApiClient();
        isolated.Mqtt.IsConnectedAndSubscribed = true;
        using (var before = await client.GetAsync("/health/ready", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        // Remove the database file: the probe opens read-write without create, so it must report Unhealthy.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var path = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(isolated.ConnectionString).DataSource;
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            File.Delete(path + suffix);
        }

        using var down = await client.GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, down.StatusCode);
        AssertReadyBody(await down.Content.ReadAsStringAsync(Ct), "Unhealthy", "Unhealthy", "Healthy");
        Assert.False(File.Exists(path), "readiness probe must not create the database file");
    }

    private static void AssertReadyBody(string body, string status, string sqlite, string mqtt)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(["status", "checks"], root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(status, root.GetProperty("status").GetString());
        var checks = root.GetProperty("checks");
        Assert.Equal(["sqlite", "mqtt"], checks.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal).Reverse().ToArray());
        Assert.Equal(sqlite, checks.GetProperty("sqlite").GetString());
        Assert.Equal(mqtt, checks.GetProperty("mqtt").GetString());
    }
}
