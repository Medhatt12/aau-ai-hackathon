using Microsoft.Extensions.Logging.Console;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.BuildingBlocks.Http;
using SpacePulse.Host.Health;
using SpacePulse.Host.Infrastructure;
using SpacePulse.Host.Realtime;
using SpacePulse.Host.Security;
using SpacePulse.Modules.Bookings;
using SpacePulse.Modules.DeviceIntegration;
using SpacePulse.Modules.Energy;
using SpacePulse.Modules.Identity;
using SpacePulse.Modules.Occupancy;
using SpacePulse.Modules.Rooms;

if (args.Length > 0 && args[0] == HealthProbe.Argument)
{
    return await HealthProbe.RunAsync(args);
}

var builder = WebApplication.CreateBuilder(args);

// US-001-AC6 / BR-032: console only; no names, e-mails, passwords or cookies in log messages.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o =>
{
    o.SingleLine = true;
    o.UseUtcTimestamp = true;
    o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
    o.ColorBehavior = LoggerColorBehavior.Disabled;
});

builder.Services.AddSingleton(TimeProvider.System);
// Malformed bodies → 400 validation.failed in every environment (never a 500 / exception page).
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new UtcDateTimeOffsetConverter()));
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = context =>
{
    var problem = context.ProblemDetails;
    if (!problem.Extensions.ContainsKey("code"))
    {
        var code = ProblemCodes.ForStatus(problem.Status ?? context.HttpContext.Response.StatusCode);
        problem.Extensions["code"] = code;
        problem.Type = ProblemCodes.TypePrefix + code;
        problem.Detail = ProblemCodes.DefaultDetail(code);
    }

    problem.Extensions["traceId"] = ApiProblem.CurrentTraceId(context.HttpContext);
});

// Must be the first hosted service: migrations + seed complete before the MQTT adapter starts.
builder.Services.AddHostedService<ModuleInitializationService>();
builder.Services.AddSpacePulseSecurity(builder.Configuration);
builder.Services.AddSpacePulseHealthChecks();
builder.Services.AddIntegrationEvents();

builder.Services.AddIdentityModule(builder.Configuration);
builder.Services.AddRoomsModule(builder.Configuration);
builder.Services.AddDeviceIntegrationModule(builder.Configuration);
builder.Services.AddOccupancyModule(builder.Configuration);
builder.Services.AddBookingsModule(builder.Configuration);
builder.Services.AddEnergyModule(builder.Configuration);

// Host/Realtime (design §6): registered after the modules so the board push runs after module handlers
// (e.g. presence check-in) for the same event; board refresh starts after module initialization.
builder.Services.AddSpacePulseRealtime();

var app = builder.Build();

if (builder.Configuration.GetValue<bool>($"{SecurityOptions.SectionName}:{nameof(SecurityOptions.TrustForwardedHeaders)}"))
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<ApiRequestBodyLimitMiddleware>();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapSpacePulseHealth();
app.MapIdentityModule();
app.MapRoomsModule();
app.MapDeviceIntegrationModule();
app.MapBookingsModule();
app.MapEnergyModule();
app.MapSpacePulseRealtime();

await app.RunAsync();
return 0;

/// <summary>Entry point (public for WebApplicationFactory).</summary>
public partial class Program;
