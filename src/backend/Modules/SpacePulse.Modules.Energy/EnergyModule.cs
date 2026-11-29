using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using SpacePulse.Modules.Energy.Application;
using SpacePulse.Modules.Energy.Contracts;
using SpacePulse.Modules.Energy.Endpoints;
using SpacePulse.Modules.Energy.Infrastructure;
using SpacePulse.Modules.Energy.Jobs;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Energy;

/// <summary>
/// Energy module entry point (FEAT-007/FEAT-008, feat-007-008 design): Eco/Comfort rule + command lifecycle (single-writer
/// engine), mode history, <c>energy</c> snapshot, E1 sustainability KPIs, E2 eco timers. Requires the host to register the
/// Occupancy (<c>IOccupancyQueries</c>), Bookings (<c>IBookingBoardQueries</c>, <c>IBookingReleaseQueries</c>), DeviceIntegration
/// (<c>IIndicatorDevices</c>, <c>IIndicatorCommandPublisher</c>) and Rooms (<c>IRoomQueries</c>) modules.
/// </summary>
public static class EnergyModule
{
    public static IServiceCollection AddEnergyModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);
        services.AddDbContext<EnergyDbContext>(o => o
            .UseModuleSqlite(connectionString, EnergyDbContext.MigrationsHistoryTable)
            .AddInterceptors(SqliteBusyTimeoutInterceptor.Instance));

        services.AddOptions<EnergyTimerOptions>().Bind(configuration.GetSection(EnergyTimerOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<EnergyOptions>().Bind(configuration.GetSection(EnergyOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddSingleton<IValidateOptions<EnergyOptions>, EnergyOptionsValidator>();
        services.AddOptions<EnergyOrganizationOptions>().Bind(configuration.GetSection(EnergyOrganizationOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EnergyOrganizationOptions>, EnergyOrganizationOptionsValidator>();
        services.AddSingleton(sp =>
        {
            var id = sp.GetRequiredService<IOptions<EnergyOrganizationOptions>>().Value.TimeZone;
            return OrganizationTimeZone.TryResolve(id, out var zone)
                ? new OrganizationTimeZone(id, zone)
                : throw new InvalidOperationException("Organization time zone is invalid (validated at startup).");
        });

        services.AddIntegrationEvents();
        services.AddSingleton<RoomEnergySnapshots>();
        services.AddSingleton<IRoomEnergyQueries>(sp => sp.GetRequiredService<RoomEnergySnapshots>());
        services.AddSingleton<EnergyInputQueue>();
        services.AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, OccupancyEnergyHandler>();
        services.AddScoped<IIntegrationEventHandler<BookingChanged>, BookingEnergyHandler>();
        services.AddScoped<IIntegrationEventHandler<IndicatorAckReceived>, AckEnergyHandler>();
        services.AddScoped<EcoTimersQuery>();
        services.AddScoped<SustainabilityQuery>();
        services.AddScoped<IModuleInitializer, EnergyInitializer>();

        // Starts after ModuleInitializationService (registered first by the host), so migrations are applied.
        services.AddHostedService<EnergyEngine>();
        return services;
    }

    public static IEndpointRouteBuilder MapEnergyModule(this IEndpointRouteBuilder endpoints)
    {
        EnergyEndpoints.Map(endpoints);
        return endpoints;
    }
}
