using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SpacePulse.Api.Tests.Infrastructure;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Bookings;

/// <summary>SR-BKG-15: the global CSRF middleware covers B1 and B4; rejected requests change nothing.</summary>
public sealed class BookingCsrfTests(BookingHostFixture host) : IClassFixture<BookingHostFixture>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => host.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static TheoryData<string, string, int> Cases()
    {
        var data = new TheoryData<string, string, int>();
        foreach (var endpoint in new[] { "B1", "B4" })
        {
            data.Add(endpoint, "text/plain", 415);
            data.Add(endpoint, "form-urlencoded", 415);
            data.Add(endpoint, "multipart", 415);
            data.Add(endpoint, "no-origin", 403);
            data.Add(endpoint, "foreign-origin", 403);
            data.Add(endpoint, "null-origin", 403);
            data.Add(endpoint, "trailing-slash-origin", 403);
            data.Add(endpoint, "valid", endpoint == "B1" ? 201 : 200);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BookingCsrf_rejects_non_json_or_wrong_origin_and_changes_nothing(string endpoint, string variant, int expected)
    {
        using var emma = await host.Factory.SignInAsync(SpacePulseApiFactory.Emma);
        string? bookingId = null;
        string path;
        string json;
        if (endpoint == "B1")
        {
            path = "/api/v1/bookings";
            json = $"{{\"roomId\":\"vega\",\"startUtc\":\"{Iso(Local(D, 10))}\",\"endUtc\":\"{Iso(Local(D, 11))}\",\"attendees\":2}}";
        }
        else
        {
            bookingId = (await emma.BookAsync("orion", Local(D, 12), Local(D, 13))).Id();
            path = $"/api/v1/bookings/{bookingId}/cancel";
            json = "{}";
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Content = variant switch
        {
            "text/plain" => new StringContent(json, Encoding.UTF8, "text/plain"),
            "form-urlencoded" => new FormUrlEncodedContent([new KeyValuePair<string, string>("roomId", "vega")]),
            "multipart" => new MultipartFormDataContent { { new StringContent(json), "body" } },
            _ => new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        var origin = variant switch
        {
            "no-origin" => null,
            "foreign-origin" => "http://localhost:4200",
            "null-origin" => "null",
            "trailing-slash-origin" => SpacePulseApiFactory.Origin + "/",
            _ => SpacePulseApiFactory.Origin,
        };
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await emma.SendAsync(request, Ct);

        Assert.Equal(expected, (int)response.StatusCode);
        if (expected == 415)
        {
            await response.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "request.json-required");
        }
        else if (expected == 403)
        {
            await response.AssertProblemAsync(HttpStatusCode.Forbidden, "request.origin-invalid");
        }

        var mine = await emma.MineAsync();
        if (endpoint == "B1")
        {
            Assert.Equal(expected == 201 ? 1 : 0, mine.Count);
        }
        else
        {
            var status = Assert.Single(mine).GetProperty("status").GetString();
            Assert.Equal(expected == 200 ? "Cancelled" : "Confirmed", status);
            Assert.Equal(bookingId, mine[0].Id());
        }
    }
}
