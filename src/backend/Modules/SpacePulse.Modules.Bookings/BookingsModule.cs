using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Bookings.Application;
using SpacePulse.Modules.Bookings.Contracts;
using SpacePulse.Modules.Bookings.Domain;
using SpacePulse.Modules.Bookings.Endpoints;
using SpacePulse.Modules.Bookings.Infrastructure;
using SpacePulse.Modules.Bookings.Jobs;
using SpacePulse.Modules.Occupancy.Contracts;

namespace SpacePulse.Modules.Bookings;

/// <summary>
/// Bookings module entry point (FEAT-002: R2, R3, B1–B4; FEAT-004: B5, S1, presence check-in, ghost evaluator, board read
/// rule). Requires the host to register the Rooms (<c>IRoomQueries</c>), Identity (<c>IUserDirectory</c>) and Occupancy
/// (<c>IOccupancyHistory</c>, <c>IIngestionStatus</c>, <c>IOccupancySettings</c>) modules and the per-user rate-limit policies.
/// </summary>
public static class BookingsModule
{
    public static IServiceCollection AddBookingsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);

        // SR-BKG-16: sensitive-data logging is never enabled for this context.
        services.AddDbContext<BookingsDbContext>(o => o
            .UseModuleSqlite(connectionString, BookingsDbContext.MigrationsHistoryTable)
            .AddInterceptors(SqliteBusyTimeoutInterceptor.Instance));

        services.AddOptions<OrganizationOptions>().Bind(configuration.GetSection(OrganizationOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<OrganizationOptions>, OrganizationOptionsValidator>();
        services.AddOptions<BookingOptions>().Bind(configuration.GetSection(BookingOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<BookingOptions>, BookingOptionsValidator>();
        services.AddOptions<BookingTimerOptions>().Bind(configuration.GetSection(BookingTimerOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<GhostEvaluatorOptions>().Bind(configuration.GetSection(GhostEvaluatorOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();

        services.AddSingleton(sp =>
        {
            var organization = sp.GetRequiredService<IOptions<OrganizationOptions>>().Value;
            var bookings = sp.GetRequiredService<IOptions<BookingOptions>>().Value;
            if (!TimeZoneResolver.TryResolve(organization.TimeZone, out var zone)
                || !BookingOptions.TryParseTime(bookings.BookableFrom, out var from)
                || !BookingOptions.TryParseTime(bookings.BookableTo, out var to))
            {
                throw new InvalidOperationException("Booking calendar options are invalid (validated at startup).");
            }

            return new BookingCalendar(zone, from, to);
        });

        services.AddIntegrationEvents();
        services.AddScoped<BookingPolicy>();
        services.AddScoped<BookingTransitions>();
        services.AddScoped<BookingQueries>();
        services.AddScoped<BookingCommands>();
        services.AddScoped<TimerSettingsQuery>();
        services.AddScoped<IBookingBoardQueries, BookingBoardQueries>();
        services.AddScoped<IBookingReleaseQueries, BookingReleaseQueries>();
        services.AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, PresenceCheckInHandler>();
        services.AddScoped<IModuleInitializer, BookingsInitializer>();

        // Starts after ModuleInitializationService (registered first by the host), so migrations are applied.
        services.AddHostedService<GhostBookingEvaluator>();
        return services;
    }

    public static IEndpointRouteBuilder MapBookingsModule(this IEndpointRouteBuilder endpoints)
    {
        BookingEndpoints.Map(endpoints);
        return endpoints;
    }
}
