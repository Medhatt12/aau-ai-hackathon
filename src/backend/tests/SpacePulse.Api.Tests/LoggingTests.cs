using System.Net;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;

namespace SpacePulse.Api.Tests;

/// <summary>US-001-AC6(c) / BR-032: logs contain no seeded e-mails, names, passwords or cookies — only user GUIDs.</summary>
public sealed class LoggingTests(SpacePulseApiFactory factory) : IClassFixture<SpacePulseApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Sign_in_flow_logs_no_personal_data_or_secrets()
    {
        using var client = factory.CreateApiClient(handleCookies: false);

        using (var failed = await client.LoginAsync(SpacePulseApiFactory.Emma, "Wrong-Pass-For-Log-Test"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var login = await client.LoginAsync(SpacePulseApiFactory.Emma);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var userId = (await login.ReadJsonAsync()).GetProperty("userId").GetString()!;
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var cookieValue = cookie[(cookie.IndexOf('=', StringComparison.Ordinal) + 1)..];

        using (var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/me"))
        {
            me.Headers.Add("Cookie", cookie);
            using var meResponse = await client.SendAsync(me, Ct);
            Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        }

        using (var logout = HttpTestExtensions.JsonPost("/api/v1/auth/logout", new { }))
        {
            logout.Headers.Add("Cookie", cookie);
            using var loggedOut = await client.SendAsync(logout, Ct);
            Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);
        }

        var logs = string.Join('\n', factory.Logs.Entries);
        Assert.Contains(userId, logs, StringComparison.OrdinalIgnoreCase); // pseudonymous id is what gets logged
        foreach (var user in new[] { SpacePulseApiFactory.Emma, SpacePulseApiFactory.Ben, SpacePulseApiFactory.Felix })
        {
            Assert.DoesNotContain(user.Email, logs, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(user.DisplayName, logs, StringComparison.Ordinal);
            Assert.DoesNotContain(user.Password, logs, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Wrong-Pass-For-Log-Test", logs, StringComparison.Ordinal);
        Assert.DoesNotContain(cookieValue, logs, StringComparison.Ordinal);
    }
}
