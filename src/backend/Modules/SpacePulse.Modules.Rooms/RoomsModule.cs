using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Rooms.Application;
using SpacePulse.Modules.Rooms.Contracts;
using SpacePulse.Modules.Rooms.Infrastructure;

namespace SpacePulse.Modules.Rooms;

/// <summary>Rooms module entry point (room catalog, R1).</summary>
public static class RoomsModule
{
    public static IServiceCollection AddRoomsModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);
        services.AddDbContext<RoomsDbContext>(o => o.UseModuleSqlite(connectionString, RoomsDbContext.MigrationsHistoryTable));
        services.AddScoped<IRoomQueries, RoomQueries>();
        services.AddScoped<IModuleInitializer, RoomsInitializer>();
        return services;
    }

    public static IEndpointRouteBuilder MapRoomsModule(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/rooms", async (IRoomQueries rooms, CancellationToken ct) => Results.Ok(await rooms.ListAsync(ct)))
            .RequireAuthorization(Policies.Employee)
            .WithTags("Rooms");
        return endpoints;
    }
}
