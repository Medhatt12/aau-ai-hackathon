using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Http;
using SpacePulse.BuildingBlocks.Security;
using SpacePulse.Modules.Identity;
using SpacePulse.Modules.Identity.Contracts;

namespace SpacePulse.Host.Security;

internal static class SecurityServiceCollectionExtensions
{
    public static IServiceCollection AddSpacePulseSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityOptions>().Bind(configuration.GetSection(SecurityOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SecurityOptions>, SecurityOptionsValidator>();

        services.AddAuthentication(SpacePulseAuthentication.Scheme).AddCookie(SpacePulseAuthentication.Scheme);
        services.AddOptions<CookieAuthenticationOptions>(SpacePulseAuthentication.Scheme)
            .Configure<IOptions<SecurityOptions>>((cookie, security) => ConfigureCookie(cookie, security.Value));

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(SpacePulseAuthentication.Scheme).RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Employee, p => p.AddAuthenticationSchemes(SpacePulseAuthentication.Scheme).RequireAuthenticatedUser().RequireClaim(SpacePulseClaimTypes.Role, Roles.All))
            .AddPolicy(Policies.FacilityManager, p => p.AddAuthenticationSchemes(SpacePulseAuthentication.Scheme).RequireAuthenticatedUser().RequireClaim(SpacePulseClaimTypes.Role, Roles.FacilityManager));

        var permits = configuration.GetSection(SecurityOptions.SectionName).Get<SecurityOptions>()?.LoginPermitsPerMinute ?? 5;
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(IdentityModule.LoginRateLimitPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = permits,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    }));
            limiter.OnRejected = async (context, _) =>
            {
                var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var value)
                    ? Math.Max(1, (int)Math.Ceiling(value.TotalSeconds))
                    : 60;
                context.HttpContext.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
                await ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status429TooManyRequests, ProblemCodes.AuthRateLimited);
            };
        });

        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<SecurityOptions>>((forwarded, security) =>
        {
            // SEC-02: keep the default loopback trust and add only the configured proxy networks.
            forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
            forwarded.ForwardLimit = 1;
            if (security.Value.TrustForwardedHeaders)
            {
                foreach (var network in security.Value.KnownProxyNetworks)
                {
                    forwarded.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            }
        });

        return services;
    }

    private static void ConfigureCookie(CookieAuthenticationOptions cookie, SecurityOptions security)
    {
        cookie.Cookie.Name = security.InsecureDevCookie ? SecurityOptions.InsecureDevCookieName : SecurityOptions.CookieName;
        cookie.Cookie.SecurePolicy = security.InsecureDevCookie ? CookieSecurePolicy.None : CookieSecurePolicy.Always;
        cookie.Cookie.HttpOnly = true;
        cookie.Cookie.SameSite = SameSiteMode.Strict;
        cookie.Cookie.Path = "/";
        cookie.Cookie.Domain = null;
        cookie.ExpireTimeSpan = TimeSpan.FromHours(8);
        cookie.SlidingExpiration = true;
        cookie.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = ValidateSessionAsync,
            OnRedirectToLogin = context => ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status401Unauthorized, ProblemCodes.AuthRequired),
            OnRedirectToAccessDenied = context => ApiProblem.WriteAsync(context.HttpContext, StatusCodes.Status403Forbidden, ProblemCodes.AuthForbidden),
            OnRedirectToLogout = _ => Task.CompletedTask,
            OnRedirectToReturnUrl = _ => Task.CompletedTask,
        };
    }

    /// <summary>US-002-AC5: the cookie is only valid while its server-side session exists (logout deletes it).</summary>
    private static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var sessionId = principal?.GetSessionId();
        var userId = principal?.GetUserId();
        var sessions = context.HttpContext.RequestServices.GetRequiredService<IUserSessionValidator>();
        if (sessionId is null || userId is null
            || !await sessions.IsActiveAsync(sessionId.Value, userId.Value, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(SpacePulseAuthentication.Scheme);
        }
    }
}
