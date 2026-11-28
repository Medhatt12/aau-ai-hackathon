using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Occupancy.Application;
using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Infrastructure;
using SpacePulse.Modules.Occupancy.Jobs;

namespace SpacePulse.Modules.Occupancy;

/// <summary>
/// Occupancy module entry point (FEAT-003, design §1–§3): current state per room, <c>occupancy_events</c> evidence log,
/// staleness sweep, window summary. References no other module; DeviceIntegration pushes sensors and messages.
/// </summary>
public static class OccupancyModule
{
    public static IServiceCollection AddOccupancyModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);

        // Hot-path writer (≈ 1 insert per accepted occupancy message): same busy handler as Bookings (design §1.4).
        services.AddDbContext<OccupancyDbContext>(o => o
            .UseModuleSqlite(connectionString, OccupancyDbContext.MigrationsHistoryTable)
            .AddInterceptors(SqliteBusyTimeoutInterceptor.Instance));

        services.AddOptions<OccupancyTimerOptions>().Bind(configuration.GetSection(OccupancyTimerOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<OccupancyOptions>().Bind(configuration.GetSection(OccupancyOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        services.AddIntegrationEvents();
        services.AddSingleton<OccupancySettings>();
        services.AddSingleton<IOccupancySettings>(sp => sp.GetRequiredService<OccupancySettings>());
        services.AddSingleton<RoomOccupancyStore>();
        services.AddSingleton<OccupancyIngestion>();
        services.AddSingleton<IOccupancyIngestion>(sp => sp.GetRequiredService<OccupancyIngestion>());
        services.AddSingleton<IIngestionStatus>(sp => sp.GetRequiredService<OccupancyIngestion>());
        services.AddSingleton<IOccupancyQueries, OccupancyQueries>();
        services.AddScoped<IOccupancyHistory, OccupancyHistory>();
        services.AddScoped<IModuleInitializer, OccupancyInitializer>();
        services.AddHostedService<OccupancyStaleSweeper>();
        return services;
    }
}
