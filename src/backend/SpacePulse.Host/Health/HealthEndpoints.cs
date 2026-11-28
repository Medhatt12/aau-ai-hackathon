using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.DeviceIntegration.Contracts;

namespace SpacePulse.Host.Health;

/// <summary><c>sqlite</c>: open the app database (without creating it) and run <c>SELECT 1</c>.</summary>
internal sealed class SqliteHealthCheck(IConfiguration configuration) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = new SqliteConnection(SpacePulseDatabase.ForProbe(SpacePulseDatabase.GetConnectionString(configuration)));
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (SqliteException)
        {
            return HealthCheckResult.Unhealthy();
        }
    }
}

/// <summary><c>mqtt</c>: MQTTnet client connected <b>and</b> subscriptions acknowledged.</summary>
internal sealed class MqttHealthCheck(IMqttConnectionState state) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.IsConnectedAndSubscribed ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
}

internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    public static IServiceCollection AddSpacePulseHealthChecks(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<SqliteHealthCheck>("sqlite", failureStatus: HealthStatus.Unhealthy, tags: [ReadyTag])
            .AddCheck<MqttHealthCheck>("mqtt", failureStatus: HealthStatus.Unhealthy, tags: [ReadyTag]);
        return services;
    }

    /// <summary>rest-api-v1 §4: live = plain text, no checks; ready = JSON {status, checks{sqlite, mqtt}}, 200/503.</summary>
    public static void MapSpacePulseHealth(this IEndpointRouteBuilder endpoints)
    {
        var statusCodes = new Dictionary<HealthStatus, int>
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
        };

        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResultStatusCodes = statusCodes })
            .AllowAnonymous()
            .DisableRateLimiting();

        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
            ResultStatusCodes = statusCodes,
            ResponseWriter = WriteReadyAsync,
        })
            .AllowAnonymous()
            .DisableRateLimiting();
    }

    private static Task WriteReadyAsync(HttpContext context, HealthReport report)
    {
        static string Name(HealthStatus status) => status == HealthStatus.Healthy ? "Healthy" : "Unhealthy";

        var checks = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, entry) in report.Entries)
        {
            checks[name] = Name(entry.Status);
        }

        context.Response.ContentType = "application/json; charset=utf-8";
        return JsonSerializer.SerializeAsync(context.Response.Body, new ReadyResponse(Name(report.Status), checks), ReadyJsonContext.Default.ReadyResponse, context.RequestAborted);
    }
}

internal sealed record ReadyResponse(string Status, IReadOnlyDictionary<string, string> Checks);

[System.Text.Json.Serialization.JsonSourceGenerationOptions(PropertyNamingPolicy = System.Text.Json.Serialization.JsonKnownNamingPolicy.CamelCase)]
[System.Text.Json.Serialization.JsonSerializable(typeof(ReadyResponse))]
internal sealed partial class ReadyJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
