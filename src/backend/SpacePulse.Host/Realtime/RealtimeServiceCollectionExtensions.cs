using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Host.Infrastructure;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Host.Realtime;

/// <summary>Host/Realtime composition: R4 snapshot, the room-status hub and its projector (design §5 R4, §6).</summary>
internal static class RealtimeServiceCollectionExtensions
{
    public static IServiceCollection AddSpacePulseRealtime(this IServiceCollection services)
    {
        services.AddSignalR(o =>
            {
                o.KeepAliveInterval = TimeSpan.FromSeconds(5);
                o.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
                o.EnableDetailedErrors = false;
                o.MaximumReceiveMessageSize = 32 * 1024; // SEC-REQ-12 (default, explicit)
            })
            .AddJsonProtocol(o =>
            {
                // Byte-identical conventions to REST: camelCase (default), PascalCase enum strings, UTC "Z" times.
                o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                o.PayloadSerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter());
            });

        services.AddIntegrationEvents();
        services.AddSingleton<RoomSequence>();
        services.AddSingleton<RealtimeConnections>();
        services.AddSingleton<RoomStatusComposer>();
        services.AddSingleton<RoomStatusBroadcaster>();
        services.AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, OccupancyRealtimeHandler>();
        services.AddScoped<IIntegrationEventHandler<RoomNoiseUpdated>, NoiseRealtimeHandler>();
        services.AddScoped<IIntegrationEventHandler<BookingChanged>, BookingRealtimeHandler>();
        services.AddScoped<IIntegrationEventHandler<RoomModeChanged>, RoomModeRealtimeHandler>();
        services.AddHostedService<RealtimePushService>();
        services.AddHostedService<BoardRefreshService>();
        return services;
    }

    public static IEndpointRouteBuilder MapSpacePulseRealtime(this IEndpointRouteBuilder endpoints)
    {
        // R4 (read budget, any signed-in role).
        endpoints.MapGet("/api/v1/rooms/status", (RoomStatusComposer composer, CancellationToken cancellationToken) => GetSnapshotAsync(composer, cancellationToken))
            .RequireAuthorization(Policies.Employee)
            .RequireRateLimiting(RateLimitPolicies.UserRead)
            .WithTags("Realtime");

        // Design §6.1: WebSockets only (the Origin check covers every /hubs/ request in CsrfProtectionMiddleware).
        endpoints.MapHub<RoomStatusHub>(RealtimeContract.HubPath, o =>
        {
            o.Transports = HttpTransportType.WebSockets;
            o.CloseOnAuthenticationExpiration = true;
        }).RequireAuthorization(Policies.Employee); // SR-RT-01: endpoint metadata in addition to the hub attribute
        return endpoints;
    }

    private static async Task<IResult> GetSnapshotAsync(RoomStatusComposer composer, CancellationToken cancellationToken) =>
        Results.Ok(await composer.ComposeAllAsync(cancellationToken));
}
