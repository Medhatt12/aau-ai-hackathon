using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace SpacePulse.Api.Tests.Infrastructure;

internal static class HttpTestExtensions
{
    public static HttpRequestMessage JsonPost(string path, object body, string? origin = SpacePulseApiFactory.Origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return request;
    }

    public static Task<HttpResponseMessage> LoginAsync(this HttpClient client, SpacePulseApiFactory.TestUser user, string? password = null) =>
        client.SendAsync(JsonPost("/api/v1/auth/login", new { email = user.Email, password = password ?? user.Password }), TestContext.Current.CancellationToken);

    public static Task<HttpResponseMessage> LogoutAsync(this HttpClient client) =>
        client.SendAsync(JsonPost("/api/v1/auth/logout", new { }), TestContext.Current.CancellationToken);

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    public static async Task<string> ReadProblemCodeAsync(this HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.ReadJsonAsync();
        return json.GetProperty("code").GetString()!;
    }

    public static StringContent RawJson(string json) => new(json, Encoding.UTF8, "application/json");
}
