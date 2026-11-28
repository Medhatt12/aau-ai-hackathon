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
using Microsoft.Extensions.Logging;
using SpacePulse.Modules.DeviceIntegration.Contracts;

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
    private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"spacepulse-test-{Guid.NewGuid():N}.db");

    public FakeMqttConnectionState Mqtt { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Optional controllable clock (replaces <see cref="TimeProvider.System"/> for this host only).</summary>
    public TimeProvider? Time { get; init; }

    /// <summary>Raw connection string of this host's temp database (for test assertions on persisted state).</summary>
    public string ConnectionString => $"Data Source={databasePath}";

    /// <summary>Test-host-only endpoint that throws (SEC-07: unhandled exceptions → generic 500 problem).</summary>
    public const string ThrowingPath = "/__test/throw";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:SpacePulse", $"Data Source={databasePath}");
        builder.UseSetting("SpacePulse:Security:AllowedOrigin", Origin);
        builder.UseSetting("SpacePulse:Mqtt:Enabled", "false");
        var users = new[] { Emma, Ben, Felix };
        for (var i = 0; i < users.Length; i++)
        {
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Email", users[i].Email);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:DisplayName", users[i].DisplayName);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Role", users[i].Role);
            builder.UseSetting($"SpacePulse:DemoUsers:{i}:Password", users[i].Password);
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
        });
    }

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
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            try
            {
                File.Delete(databasePath + suffix);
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
