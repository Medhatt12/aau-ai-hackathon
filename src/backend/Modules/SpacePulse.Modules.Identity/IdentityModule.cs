using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Modules;
using SpacePulse.BuildingBlocks.Persistence;
using SpacePulse.Modules.Identity.Application;
using SpacePulse.Modules.Identity.Contracts;
using SpacePulse.Modules.Identity.Domain;
using SpacePulse.Modules.Identity.Endpoints;
using SpacePulse.Modules.Identity.Infrastructure;

namespace SpacePulse.Modules.Identity;

/// <summary>Identity module entry point (ADR-0003, ADR-0007).</summary>
public static class IdentityModule
{
    /// <summary>Rate-limiter policy name the host must register for A1 (5/min per IP).</summary>
    public const string LoginRateLimitPolicy = IdentityEndpoints.LoginRateLimitPolicy;

    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var connectionString = SpacePulseDatabase.GetConnectionString(configuration);
        services.AddDbContext<IdentityDbContext>(o => o.UseModuleSqlite(connectionString, IdentityDbContext.MigrationsHistoryTable));

        services.AddOptions<DemoUsersOptions>()
            .Configure(o => configuration.GetSection(DemoUsersOptions.SectionName).Bind(o.Users))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<DemoUsersOptions>, DemoUsersOptionsValidator>();

        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddScoped<AuthService>();
        services.AddScoped<IUserSessionValidator>(sp => sp.GetRequiredService<AuthService>());
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IModuleInitializer, IdentityInitializer>();
        return services;
    }

    public static IEndpointRouteBuilder MapIdentityModule(this IEndpointRouteBuilder endpoints)
    {
        IdentityEndpoints.Map(endpoints);
        return endpoints;
    }
}
