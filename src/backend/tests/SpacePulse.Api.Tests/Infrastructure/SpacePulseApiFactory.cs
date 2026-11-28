using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SpacePulse.Modules.DeviceIntegration.Contracts;
using Xunit;

namespace SpacePulse.Api.Tests.Infrastructure;

/// <summary>
/// Host under test: temp-file SQLite, MQTT adapter disabled + fake connection state, test passwords from config,
/// AllowedOrigin = https://localhost (ADR-0007 revision note), captured logs.
/// </summary>
public sealed class SpacePulseApiFactory : WebApplicationFactory<Program>
{
    public const string Origin = "https://localhost";
    public const string TestClientIpHeader = "X-Test-Client-Ip";

    public static readonly TestUser Emma = new("emma@spacepulse.local", "Emma", "Employee", "Emma-Test-Pass-1!");
    public static readonly TestUser Ben = new("ben@spacepulse.local", "Ben", "Employee", "Ben-Test-Pass-2!");
    public static readonly TestUser Felix = new("felix@spacepulse.local", "Felix", "FacilityManager", "Felix-Test-Pass-3!");

    private static int clientCounter;

    public FakeMqttConnectionState Mqtt { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Optional controllable clock (replaces <see cref="TimeProvider.System"/> for this host only).</summary>
    public TimeProvider? Time { get; init; }

    /// <summary>SQLite file of this host (default: a fresh temp file). Reuse a path to simulate a backend restart.</summary>
    public string DatabasePath { get; init; } = NewTempDatabasePath();

    /// <summary>Keep the database file on dispose (restart tests delete it themselves).</summary>
    public bool KeepDatabase { get; init; }

    /// <summary>Additional demo users (<c>SpacePulse:DemoUsers:{3..}</c>), e.g. the 10 test-only users of US-005-AC3.</summary>
    public IReadOnlyList<TestUser> ExtraUsers { get; init; } = [];

    /// <summary>Extra configuration applied after the test defaults (wins over them).</summary>
    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    /// <summary>
    /// Run the Bookings <c>GhostBookingEvaluator</c> hosted service (tick 1 s, settle 1 s unless <see cref="Settings"/> override).
    /// Off by default so booking tests that move the clock past a grace expiry are not changed by a background decision.
    /// </summary>
    public bool GhostEvaluator { get; init; }

    /// <summary>Extra test service registrations (applied last), e.g. a recording <c>BookingChanged</c> handler.</summary>
    public Action<IServiceCollection>? ConfigureServices { get; init; }

    /// <summary>Raw connection string of this host's temp database (for test assertions on persisted state).</summary>
    public string ConnectionString => $"Data Source={DatabasePath}";

    public static string NewTempDatabasePath() => Path.Combine(Path.GetTempPath(), $"spacepulse-test-{Guid.NewGuid():N}.db");

    /// <summary>Test-host-only endpoint that throws (SEC-07: unhandled exceptions → generic 500 problem).</summary>
    public const string ThrowingPath = "/__test/throw";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:SpacePulse", ConnectionString);
        builder.UseSetting("SpacePulse:Security:AllowedOrigin", Origin);
        builder.UseSetting("SpacePulse:Mqtt:Enabled", "false");

        // Per-user API budgets (SR-BKG-11) are effectively unlimited unless a test lowers them via Settings.
        builder.UseSetting("SpacePulse:Security:UserWritePermitsPerMinute", "100000");
        builder.UseSetting("SpacePulse:Security:UserReadPermitsPerMinute", "100000");
        builder.UseSetting("SpacePulse:Bookings:GhostSweepIntervalSeconds", "1");
        builder.UseSetting("SpacePulse:Bookings:GhostSettleSeconds", "1");
        var users = new[] { Emma, Ben, Felix }.Concat(ExtraUsers).ToArray();
        for (var i = 0; i < users.Length; i++)
        {
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Email", users[i].Email);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:DisplayName", users[i].DisplayName);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Role", users[i].Role);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Password", users[i].Password);
        }

        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMqttConnectionState>();
            services.AddSingleton<IMqttConnectionState>(Mqtt);
            services.AddSingleton<ILoggerProvider>(Logs);
            services.AddSingleton<IStartupFilter, TestClientIpStartupFilter>();
            if (Time is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(Time);
            }

            if (!GhostEvaluator)
            {
                var evaluator = services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType?.Name == GhostEvaluatorTypeName).ToList();
                Assert.Single(evaluator); // guard: the registration this switch relies on still exists
                services.Remove(evaluator[0]);
            }

            ConfigureServices?.Invoke(services);
        });
    }

    private const string GhostEvaluatorTypeName = "GhostBookingEvaluator";

    /// <summary>Client with its own simulated remote IP (independent login rate-limit partition).</summary>
    public HttpClient CreateApiClient(bool handleCookies = true)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = handleCookies,
            AllowAutoRedirect = false,
        });
        var n = Interlocked.Increment(ref clientCounter);
        client.DefaultRequestHeaders.Add(TestClientIpHeader, $"10.{(n >> 16) & 255}.{(n >> 8) & 255}.{n & 255}");
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        if (!KeepDatabase)
        {
            DeleteDatabase(DatabasePath);
        }
    }

    /// <summary>Best-effort removal of a test database file and its WAL/SHM side files.</summary>
    public static void DeleteDatabase(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(path + suffix);
            }
            catch (IOException)
            {
                // best effort temp cleanup
            }
        }
    }

    public sealed record TestUser(string Email, string DisplayName, string Role, string Password);

    private sealed class TestClientIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (context.Request.Headers.TryGetValue(TestClientIpHeader, out var ip) && IPAddress.TryParse(ip, out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                return nextMiddleware(context);
            });
            next(app);

            // SEC-07: reached only when no real endpoint matched (after the app's exception handler and authorization).
            app.Map(ThrowingPath, branch => branch.Run(_ =>
                throw new InvalidOperationException(@"test-secret-detail C:\secret\path\File.cs")));
        };
    }
}

public sealed class FakeMqttConnectionState : IMqttConnectionState
{
    public bool IsConnectedAndSubscribed { get; set; }
}

/// <summary>Captures every log message (formatted text + exception) for BR-032 assertions.</summary>
public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> entries = new();

    public IReadOnlyCollection<string> Entries => entries.ToArray();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, entries);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string category, ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var structured = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? string.Join(';', pairs.Select(p => $"{p.Key}={p.Value}"))
                : string.Empty;
            entries.Enqueue($"{logLevel} {category}: {formatter(state, exception)} [{structured}] {exception}");
        }
    }
}
