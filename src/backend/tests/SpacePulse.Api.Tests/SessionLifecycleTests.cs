using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SpacePulse.Api.Tests.Infrastructure;
using SpacePulse.BuildingBlocks.Modules;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>SEC-04 (seed reconciliation), SEC-05 (session replacement, absolute lifetime) and CR-03 (INTEGER timestamps).</summary>
public sealed class SessionLifecycleTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 27, 8, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Session_created_at_is_persisted_as_integer_unix_milliseconds()
    {
        using var factory = new SpacePulseApiFactory { Time = new FakeTimeProvider(Start) };
        using var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(SpacePulseApiFactory.Emma);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var rows = await QueryAsync(factory, "SELECT typeof(CreatedAtUtc), CreatedAtUtc FROM identity_sessions");

        var row = Assert.Single(rows);
        Assert.Equal("integer", row[0]);
        Assert.Equal(Start.ToUnixTimeMilliseconds(), (long)row[1]!);
    }

    [Fact]
    public async Task Login_with_a_valid_session_cookie_revokes_the_previous_session()
    {
        using var factory = new SpacePulseApiFactory();
        using var client = factory.CreateApiClient(handleCookies: false);
        using var first = await client.LoginAsync(SpacePulseApiFactory.Emma);
        var firstCookie = CookieOf(first);

        using var second = HttpTestExtensions.JsonPost("/api/v1/auth/login", new { email = SpacePulseApiFactory.Emma.Email, password = SpacePulseApiFactory.Emma.Password });
        second.Headers.Add("Cookie", firstCookie);
        using var secondResponse = await client.SendAsync(second, Ct);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondCookie = CookieOf(secondResponse);

        Assert.Equal(HttpStatusCode.Unauthorized, await MeStatusAsync(client, firstCookie));
        Assert.Equal(HttpStatusCode.OK, await MeStatusAsync(client, secondCookie));
        Assert.Equal(1L, await ScalarAsync(factory, "SELECT COUNT(*) FROM identity_sessions"));
    }

    [Fact]
    public async Task Session_is_rejected_and_purged_after_eight_hours_even_with_sliding_cookie_renewal()
    {
        var time = new FakeTimeProvider(Start);
        using var factory = new SpacePulseApiFactory { Time = time };
        using var client = factory.CreateApiClient();
        using var login = await client.LoginAsync(SpacePulseApiFactory.Ben);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        time.Advance(TimeSpan.FromHours(5)); // past half of the cookie window → sliding renewal
        using (var renewed = await client.GetAsync("/api/v1/auth/me", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        }

        time.Advance(TimeSpan.FromHours(3) + TimeSpan.FromMinutes(1));
        using var expired = await client.GetAsync("/api/v1/auth/me", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        Assert.Equal(0L, await ScalarAsync(factory, "SELECT COUNT(*) FROM identity_sessions"));
    }

    [Fact]
    public async Task Startup_initialization_purges_sessions_older_than_eight_hours()
    {
        var time = new FakeTimeProvider(Start);
        using var factory = new SpacePulseApiFactory { Time = time };
        using var oldClient = factory.CreateApiClient();
        using (var login = await oldClient.LoginAsync(SpacePulseApiFactory.Emma))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        time.Advance(TimeSpan.FromHours(7));
        using var freshClient = factory.CreateApiClient();
        using (var login = await freshClient.LoginAsync(SpacePulseApiFactory.Ben))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        time.Advance(TimeSpan.FromHours(1) + TimeSpan.FromMinutes(1));
        await RunIdentityInitializerAsync(factory);

        Assert.Equal(1L, await ScalarAsync(factory, "SELECT COUNT(*) FROM identity_sessions"));
    }

    [Fact]
    public async Task Seeding_deletes_users_no_longer_configured_together_with_their_sessions()
    {
        using var factory = new SpacePulseApiFactory();
        using var client = factory.CreateApiClient();
        using (var login = await client.LoginAsync(SpacePulseApiFactory.Emma))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var ghostId = Guid.NewGuid().ToString().ToUpperInvariant();
        await ExecuteAsync(
            factory,
            "INSERT INTO identity_users (Id, OrganizationId, Email, DisplayName, Role, PasswordHash) " +
            "SELECT $id, OrganizationId, 'ghost@spacepulse.local', 'Ghost', 'FacilityManager', PasswordHash FROM identity_users LIMIT 1;" +
            "INSERT INTO identity_sessions (Id, UserId, CreatedAtUtc) VALUES ($sid, $id, $now);",
            ("$id", ghostId),
            ("$sid", Guid.NewGuid().ToString().ToUpperInvariant()),
            ("$now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));

        await RunIdentityInitializerAsync(factory);

        Assert.Equal(0L, await ScalarAsync(factory, "SELECT COUNT(*) FROM identity_users WHERE Email = 'ghost@spacepulse.local'"));
        Assert.Equal(0L, await ScalarAsync(factory, $"SELECT COUNT(*) FROM identity_sessions WHERE UserId = '{ghostId}'"));
        Assert.Equal(3L, await ScalarAsync(factory, "SELECT COUNT(*) FROM identity_users"));

        // Unchanged configured user keeps the session (seeding is idempotent).
        using var me = await client.GetAsync("/api/v1/auth/me", Ct);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Seeding_revokes_sessions_when_a_configured_users_role_changes()
    {
        using var factory = new SpacePulseApiFactory();
        using var felix = factory.CreateApiClient();
        using (var login = await felix.LoginAsync(SpacePulseApiFactory.Felix))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Stored role differs from configuration (= configuration changed between restarts).
        await ExecuteAsync(factory, "UPDATE identity_users SET Role = 'Employee' WHERE Email = $email", ("$email", SpacePulseApiFactory.Felix.Email));

        await RunIdentityInitializerAsync(factory);

        using var me = await felix.GetAsync("/api/v1/auth/me", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal("FacilityManager", (string?)await ScalarAsync(factory, "SELECT Role FROM identity_users WHERE Email = 'felix@spacepulse.local'"));
    }

    [Fact]
    public async Task Seeding_revokes_sessions_when_a_configured_users_password_changes()
    {
        using var factory = new SpacePulseApiFactory();
        using var ben = factory.CreateApiClient();
        using var emma = factory.CreateApiClient();
        using (var login = await ben.LoginAsync(SpacePulseApiFactory.Ben))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        using (var login = await emma.LoginAsync(SpacePulseApiFactory.Emma))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        // Stored hash no longer matches the configured password (= password rotated between restarts).
        await ExecuteAsync(
            factory,
            "UPDATE identity_users SET PasswordHash = (SELECT PasswordHash FROM identity_users WHERE Email = $other) WHERE Email = $email",
            ("$other", SpacePulseApiFactory.Emma.Email),
            ("$email", SpacePulseApiFactory.Ben.Email));

        await RunIdentityInitializerAsync(factory);

        using (var me = await ben.GetAsync("/api/v1/auth/me", Ct))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        }

        using (var me = await emma.GetAsync("/api/v1/auth/me", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        using var relogin = await ben.LoginAsync(SpacePulseApiFactory.Ben);
        Assert.Equal(HttpStatusCode.OK, relogin.StatusCode);
    }

    private static async Task RunIdentityInitializerAsync(SpacePulseApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetServices<IModuleInitializer>().Single(m => m.ModuleName == "Identity");
        await identity.InitializeAsync(Ct);
    }

    private static string CookieOf(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }

    private static async Task<HttpStatusCode> MeStatusAsync(HttpClient client, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me");
        request.Headers.Add("Cookie", cookie);
        using var response = await client.SendAsync(request, Ct);
        return response.StatusCode;
    }

    private static async Task<object?> ScalarAsync(SpacePulseApiFactory factory, string sql) =>
        (await QueryAsync(factory, sql)).Single()[0];

    private static async Task<List<object?[]>> QueryAsync(SpacePulseApiFactory factory, string sql)
    {
        await using var connection = new SqliteConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var rows = new List<object?[]>();
        while (await reader.ReadAsync(Ct))
        {
            var values = new object?[reader.FieldCount];
            reader.GetValues(values!);
            rows.Add(values);
        }

        return rows;
    }

    private static async Task ExecuteAsync(SpacePulseApiFactory factory, string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqliteConnection(factory.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(Ct);
    }
}
