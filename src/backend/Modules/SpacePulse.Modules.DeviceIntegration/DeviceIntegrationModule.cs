using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.DeviceIntegration.Application;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.DeviceIntegration.Infrastructure;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.DeviceIntegration.Jobs;

namespace SpacePulse.Modules.DeviceIntegration;

/// <summary>DeviceIntegration module entry point (registry, MQTT ingestion, D1 device list).</summary>
public static class DeviceIntegrationModule
{
    public static IServiceCollection AddDeviceIntegrationModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ContractSchemas.EnsureLoaded();

        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);
        services.AddDbContext<DeviceIntegrationDbContext>(o => o.UseModuleSqlite(connectionString, DeviceIntegrationDbContext.MigrationsHistoryTable));

        services.AddOptions<DeviceTimerOptions>().Bind(configuration.GetSection(DeviceTimerOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<MqttOptions>().Bind(configuration.GetSection(MqttOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<MqttOptions>, MqttOptionsValidator>();

        services.AddIntegrationEvents();
        services.AddSingleton<DeviceRegistry>();
        services.AddSingleton<DeviceStateStore>();
        services.AddSingleton<IDeviceMessageSink, DeviceIngestionPipeline>();
        services.AddSingleton<MqttConnectionState>();
        services.AddSingleton<IMqttConnectionState>(sp => sp.GetRequiredService<MqttConnectionState>());
        services.AddSingleton<IDeviceQueries, DeviceQueries>();

        // FEAT-007 (feat-007-008 design §2): indicator devices, command publish transport + publisher (Energy engine only).
        services.AddSingleton<IIndicatorDevices, IndicatorDevices>();
        services.AddSingleton<MqttPublishTransport>();
        services.AddSingleton<IMqttPublishTransport>(sp => sp.GetRequiredService<MqttPublishTransport>());
        services.AddSingleton<IIndicatorCommandPublisher, IndicatorCommandPublisher>();
        services.AddScoped<IModuleInitializer, DeviceIntegrationInitializer>();
        services.AddHostedService<MqttAdapterService>();
        return services;
    }

    public static IEndpointRouteBuilder MapDeviceIntegrationModule(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/devices", async (IDeviceQueries devices, CancellationToken ct) => Results.Ok(await devices.ListAsync(ct)))
            .RequireAuthorization(Policies.FacilityManager)
            .WithTags("Devices");
        return endpoints;
    }
}
