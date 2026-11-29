using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using SpacePulse.Api.Tests.Infrastructure;
using SpacePulse.Host.Realtime;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Realtime;

/// <summary>
/// <c>signalr:room-status@v1</c> + R4 (design §5/§6): BT-14 (auth/Origin, no client methods), BT-11 (snapshot + property
/// allow-list for R4 and hub payload), push on occupancy change, <c>MyBookingChanged</c> only to the booker, CSRF regression.
/// BT-12 (latency statistics) is NOT_RUN under waiver W-ITER02-1.
/// </summary>
public sealed class RoomStatusHubTests
{
    private const string HubPath = "/hubs/v1/room-status";
    private const string TitleMarker = "TITLE-MARKER-7f3a";

    /// <summary>Every property name that may appear anywhere in a <c>RoomStatus</c> / <c>RoomStatusChanged</c> payload.</summary>
    private static readonly HashSet<string> RoomStatusProperties = new(StringComparer.Ordinal)
    {
        "contractVersion", "pushedAtUtc", "roomId", "name", "capacity", "sequence", "booking", "now", "currentUntilUtc",
        "nextStartUtc", "unconfirmed", "occupancy", "state", "unknownReason", "evidenceClass", "lastUpdatedUtc", "receivedAtUtc", "energy",
        "noise", "level", "levelDbA", "calibrated",

        // v1.2 RoomEnergy (FEAT-007)
        "mode", "unconfirmedReason", "reason", "nextBookingStartUtc", "decidedAtUtc", "confirmedAtUtc",
    };

    /// <summary><c>RoomEnergy</c> members in wire order (rest-api-v1 v1.2).</summary>
    internal static readonly string[] RoomEnergyProperties =
        ["mode", "state", "unconfirmedReason", "reason", "nextBookingStartUtc", "decidedAtUtc", "confirmedAtUtc", "evidenceClass"];

    /// <summary><c>noise</c> members that are null when the level is Unknown and no value was ever received (v1.1).</summary>
    private static readonly string[] NullWhenUnknown = ["levelDbA", "calibrated", "receivedAtUtc"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BT14_hub_requires_session_and_exact_origin_and_has_no_client_methods()
    {
        using var factory = new SpacePulseApiFactory();
        var cookie = await SessionCookieAsync(factory, SpacePulseApiFactory.Emma);
        using var http = factory.CreateApiClient(handleCookies: false);

        // No cookie, valid Origin ⇒ 401 auth.required (CSRF branch passes, authentication fails).
        using (var response = await http.SendAsync(HubRequest(origin: SpacePulseApiFactory.Origin, cookie: null), Ct))
        {
            await response.AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.required");
        }

        // Foreign / missing / duplicated Origin ⇒ 403 request.origin-invalid even with a valid session (before auth).
        foreach (var origin in new[] { "https://evil.example", null, "https://localhost.evil.example" })
        {
            using var response = await http.SendAsync(HubRequest(origin, cookie), Ct);
            await response.AssertProblemAsync(HttpStatusCode.Forbidden, "request.origin-invalid");
        }

        using (var request = HubRequest(SpacePulseApiFactory.Origin, cookie))
        {
            request.Headers.Add("Origin", SpacePulseApiFactory.Origin);
            using var response = await http.SendAsync(request, Ct);
            await response.AssertProblemAsync(HttpStatusCode.Forbidden, "request.origin-invalid");
        }

        // The JSON content-type rule is off under /hubs/ (a text/plain POST is judged on Origin/auth only).
        using (var request = new HttpRequestMessage(HttpMethod.Post, HubPath + "/negotiate") { Content = new StringContent("x", Encoding.UTF8, "text/plain") })
        {
            request.Headers.Add("Origin", "https://evil.example");
            using var response = await http.SendAsync(request, Ct);
            await response.AssertProblemAsync(HttpStatusCode.Forbidden, "request.origin-invalid");
        }

        // WebSocket handshake with a foreign Origin or without session fails; a valid one connects.
        await using (var foreign = Connect(factory, cookie, "https://evil.example"))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => foreign.StartAsync(Ct));
        }

        await using (var anonymous = Connect(factory, cookie: null, SpacePulseApiFactory.Origin))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => anonymous.StartAsync(Ct));
        }

        await using var valid = Connect(factory, cookie, SpacePulseApiFactory.Origin);
        await valid.StartAsync(Ct);
        Assert.Equal(HubConnectionState.Connected, valid.State);

        // G5: no client-callable hub methods (also not the lifecycle overrides or group management).
        foreach (var method in new[] { "OnConnectedAsync", "JoinGroup", "AddToGroupAsync", "SendAsync" })
        {
            await Assert.ThrowsAsync<HubException>(() => valid.InvokeAsync(method, Ct));
        }

        var declared = typeof(RoomStatusHub).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => m.GetBaseDefinition().DeclaringType == typeof(RoomStatusHub))
            .Select(m => m.Name)
            .ToList();
        Assert.Empty(declared);
    }

    [Fact]
    public async Task BT11_R4_snapshot_lists_all_rooms_sorted_with_semantics_and_no_identity_and_hub_payload_uses_the_same_allow_list()
    {
        var clock = new TestClock(Now);
        using var factory = new SpacePulseApiFactory { Time = clock };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booked = await emma.BookAsync("orion", Now, Now.AddHours(1), title: TitleMarker);

        using var response = await emma.GetAsync("/api/v1/rooms/status", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(Ct);
        using var document = JsonDocument.Parse(text);
        var snapshot = document.RootElement;

        Assert.Equal(["generatedAtUtc", "rooms"], snapshot.EnumerateObject().Select(p => p.Name).ToArray());
        var rooms = snapshot.GetProperty("rooms").EnumerateArray().ToList();
        Assert.Equal(["Atlas", "Cygnus", "Lyra", "Nova", "Orion", "Polaris", "Vega"], rooms.Select(r => r.GetProperty("name").GetString()).ToArray());
        foreach (var room in rooms)
        {
            AssertRoomStatusShape(room);
        }

        // US-009-AC6 / BR-018: 6 × SIMULATED, Atlas without sensor ⇒ Unknown/NoSensor, evidenceClass + times null.
        Assert.Equal(6, rooms.Count(r => r.GetProperty("occupancy").GetProperty("evidenceClass").GetString() == "SIMULATED"));
        var atlas = rooms.Single(r => r.GetProperty("roomId").GetString() == "atlas").GetProperty("occupancy");
        Assert.Equal(("Unknown", "NoSensor"), (atlas.GetProperty("state").GetString(), atlas.GetProperty("unknownReason").GetString()));
        Assert.Equal(JsonValueKind.Null, atlas.GetProperty("evidenceClass").ValueKind);
        Assert.Equal(JsonValueKind.Null, atlas.GetProperty("lastUpdatedUtc").ValueKind);

        // Board rule V-13: Orion booked now; other rooms Free. No booking id, title or names anywhere (BR-009).
        var orion = rooms.Single(r => r.GetProperty("roomId").GetString() == "orion");
        Assert.Equal("Booked", orion.GetProperty("booking").GetProperty("now").GetString());
        Assert.Equal(Now.AddHours(1), orion.GetProperty("booking").Time("currentUntilUtc"));
        Assert.False(orion.GetProperty("booking").GetProperty("unconfirmed").GetBoolean());
        Assert.Equal("Free", rooms.Single(r => r.GetProperty("roomId").GetString() == "vega").GetProperty("booking").GetProperty("now").GetString());
        AssertNoIdentity(text, booked.Id());

        // Hub payload: same allow-list, same sequence space (strictly newer than the snapshot).
        var cookie = await SessionCookieAsync(factory, SpacePulseApiFactory.Ben);
        await using var hub = Connect(factory, cookie, SpacePulseApiFactory.Origin);
        var received = new ConcurrentQueue<string>();
        hub.On<JsonElement>(RealtimeContract.RoomStatusChanged, payload => received.Enqueue(payload.GetRawText()));
        await hub.StartAsync(Ct);
        var feed = new DeviceFeed(factory, clock);
        Assert.True((await feed.SendAsync("orion", "occupied")).Accepted);

        var pushed = await WaitForAsync(
            received,
            p => p.GetProperty("roomId").GetString() == "orion" && p.GetProperty("occupancy").GetProperty("state").GetString() == "Occupied"
                && p.GetProperty("booking").GetProperty("now").GetString() == "CheckedIn",
            context: () => string.Join('\n', factory.Logs.Entries.Where(e => e.Contains("Presence", StringComparison.Ordinal) || e.Contains("checked in", StringComparison.Ordinal) || e.Contains("Realtime", StringComparison.Ordinal))));
        AssertRoomStatusShape(pushed.Element, hub: true);
        Assert.Equal(1, pushed.Element.GetProperty("contractVersion").GetInt32());
        Assert.True(pushed.Element.GetProperty("sequence").GetInt64() > orion.GetProperty("sequence").GetInt64());

        // Occupied inside the check-in window ⇒ presence check-in (US-011-AC2) ⇒ board shows "CheckedIn" (V-13).
        AssertNoIdentity(pushed.Raw, booked.Id());
    }

    [Fact]
    public async Task Occupancy_change_pushes_RoomStatusChanged_and_booking_change_reaches_only_the_booker()
    {
        var clock = new TestClock(Now);
        using var factory = new SpacePulseApiFactory { Time = clock };
        await using var emmaHub = Connect(factory, await SessionCookieAsync(factory, SpacePulseApiFactory.Emma), SpacePulseApiFactory.Origin);
        await using var benHub = Connect(factory, await SessionCookieAsync(factory, SpacePulseApiFactory.Ben), SpacePulseApiFactory.Origin);
        var board = new ConcurrentQueue<string>();
        var emmaBookings = new ConcurrentQueue<string>();
        var benBookings = new ConcurrentQueue<string>();
        benHub.On<JsonElement>(RealtimeContract.RoomStatusChanged, p => board.Enqueue(p.GetRawText()));
        emmaHub.On<JsonElement>(RealtimeContract.MyBookingChanged, p => emmaBookings.Enqueue(p.GetRawText()));
        benHub.On<JsonElement>(RealtimeContract.MyBookingChanged, p => benBookings.Enqueue(p.GetRawText()));
        await emmaHub.StartAsync(Ct);
        await benHub.StartAsync(Ct);

        // Occupancy change (US-009-AC2): Vacant → Occupied in Lyra ⇒ RoomStatusChanged with the new state.
        var feed = new DeviceFeed(factory, clock);
        Assert.True((await feed.SendAsync("lyra", "vacant")).Accepted);
        await WaitForAsync(board, p => p.GetProperty("roomId").GetString() == "lyra" && p.GetProperty("occupancy").GetProperty("state").GetString() == "Vacant");
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.True((await feed.SendAsync("lyra", "occupied")).Accepted);
        var occupied = await WaitForAsync(board, p => p.GetProperty("roomId").GetString() == "lyra" && p.GetProperty("occupancy").GetProperty("state").GetString() == "Occupied");
        Assert.Equal(clock.GetUtcNow(), occupied.Element.GetProperty("occupancy").Time("receivedAtUtc"));
        Assert.Equal("SIMULATED", occupied.Element.GetProperty("occupancy").GetProperty("evidenceClass").GetString());

        // Booking change ⇒ board push for the room (G6) + MyBookingChanged only to the booker (G3).
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        var booking = await emma.BookAsync("nova", Now, Now.AddHours(1), title: TitleMarker);
        await WaitForAsync(board, p => p.GetProperty("roomId").GetString() == "nova" && p.GetProperty("booking").GetProperty("now").GetString() == "Booked");
        var mine = await WaitForAsync(emmaBookings, p => p.GetProperty("booking").GetProperty("bookingId").GetString() == booking.Id());
        Assert.Equal(("Created", 1), (mine.Element.GetProperty("reason").GetString(), mine.Element.GetProperty("contractVersion").GetInt32()));
        await Task.Delay(300, Ct);
        Assert.Empty(benBookings);
        Assert.All(board, raw => Assert.DoesNotContain(TitleMarker, raw, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Noise_is_in_the_R4_snapshot_and_a_noise_value_pushes_RoomStatusChanged()
    {
        // US-034-AC1/AC3/AC4 (v1.1 RoomStatus.noise): Atlas and rooms without a value are Unknown with nulls; a value is
        // classified at composition time and pushed.
        var clock = new TestClock(Now);
        using var factory = new SpacePulseApiFactory { Time = clock };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        await using var hub = Connect(factory, await SessionCookieAsync(factory, SpacePulseApiFactory.Ben), SpacePulseApiFactory.Origin);
        var board = new ConcurrentQueue<string>();
        hub.On<JsonElement>(RealtimeContract.RoomStatusChanged, p => board.Enqueue(p.GetRawText()));
        await hub.StartAsync(Ct);

        var ingestion = factory.Services.GetRequiredService<IOccupancyIngestion>();
        await ingestion.RecordNoiseAsync(new NoiseObservation("sim-orion-01", "orion", 35.0, false, clock.GetUtcNow()), Ct);

        var pushed = await WaitForAsync(board, p => p.GetProperty("roomId").GetString() == "orion" && p.GetProperty("noise").GetProperty("level").GetString() == "Quiet");
        AssertRoomStatusShape(pushed.Element, hub: true);

        using var response = await emma.GetAsync("/api/v1/rooms/status", Ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var rooms = document.RootElement.GetProperty("rooms").EnumerateArray().ToList();
        var orion = rooms.Single(r => r.GetProperty("roomId").GetString() == "orion").GetProperty("noise");
        Assert.Equal("Quiet", orion.GetProperty("level").GetString());
        Assert.Equal(35.0, orion.GetProperty("levelDbA").GetDouble());
        Assert.False(orion.GetProperty("calibrated").GetBoolean());
        Assert.Equal(clock.GetUtcNow(), orion.Time("receivedAtUtc"));
        foreach (var roomId in new[] { "atlas", "vega" })
        {
            var noise = rooms.Single(r => r.GetProperty("roomId").GetString() == roomId).GetProperty("noise");
            Assert.Equal("Unknown", noise.GetProperty("level").GetString());
            Assert.All(NullWhenUnknown, name => Assert.Equal(JsonValueKind.Null, noise.GetProperty(name).ValueKind));
        }
    }

    [Fact]
    public async Task Api_post_with_text_plain_is_still_415()
    {
        using var factory = new SpacePulseApiFactory();
        using var client = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/bookings") { Content = new StringContent("{}", Encoding.UTF8, "text/plain") };
        request.Headers.Add("Origin", SpacePulseApiFactory.Origin);

        using var response = await client.SendAsync(request, Ct);

        await response.AssertProblemAsync(HttpStatusCode.UnsupportedMediaType, "request.json-required");
    }

    private static void AssertRoomStatusShape(JsonElement room, bool hub = false)
    {
        var expectedTop = new List<string> { "roomId", "name", "capacity", "sequence", "booking", "occupancy", "noise", "energy" };
        if (hub)
        {
            expectedTop.InsertRange(0, ["contractVersion", "pushedAtUtc"]);
        }

        Assert.Equal(expectedTop, room.EnumerateObject().Select(p => p.Name).ToList());
        Assert.Equal(["now", "currentUntilUtc", "nextStartUtc", "unconfirmed"], room.GetProperty("booking").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(
            ["state", "unknownReason", "evidenceClass", "lastUpdatedUtc", "receivedAtUtc"],
            room.GetProperty("occupancy").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(["level", "levelDbA", "calibrated", "receivedAtUtc"], room.GetProperty("noise").EnumerateObject().Select(p => p.Name).ToArray());

        // v1.2: energy is null (Atlas: no indicator device; others before their first decision) or a complete RoomEnergy.
        var energy = room.GetProperty("energy");
        if (room.GetProperty("roomId").GetString() == "atlas")
        {
            Assert.Equal(JsonValueKind.Null, energy.ValueKind);
        }
        else if (energy.ValueKind != JsonValueKind.Null)
        {
            Assert.Equal(RoomEnergyProperties, energy.EnumerateObject().Select(p => p.Name).ToArray());
        }

        Assert.All(AllPropertyNames(room), name => Assert.Contains(name, RoomStatusProperties));
    }

    private static void AssertNoIdentity(string json, string bookingId)
    {
        Assert.DoesNotContain(bookingId, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TitleMarker, json, StringComparison.Ordinal);
        foreach (var user in new[] { SpacePulseApiFactory.Emma, SpacePulseApiFactory.Ben, SpacePulseApiFactory.Felix })
        {
            Assert.DoesNotContain(user.Email, json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"" + user.DisplayName + "\"", json, StringComparison.Ordinal);
        }

        foreach (var forbidden in new[] { "bookingId", "userId", "title", "displayName", "bookerDisplayName" })
        {
            Assert.DoesNotContain("\"" + forbidden + "\"", json, StringComparison.Ordinal);
        }
    }

    private static IEnumerable<string> AllPropertyNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                yield return property.Name;
                foreach (var nested in AllPropertyNames(property.Value))
                {
                    yield return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                foreach (var nested in AllPropertyNames(item))
                {
                    yield return nested;
                }
            }
        }
    }

    private static async Task<(JsonElement Element, string Raw)> WaitForAsync(ConcurrentQueue<string> messages, Func<JsonElement, bool> predicate, int timeoutSeconds = 5, Func<string>? context = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            foreach (var raw in messages.ToArray())
            {
                using var document = JsonDocument.Parse(raw);
                if (predicate(document.RootElement))
                {
                    return (document.RootElement.Clone(), raw);
                }
            }

            await Task.Delay(50, Ct);
        }

        Assert.Fail($"No matching hub message within {timeoutSeconds} s; received: {string.Join(" | ", messages)}\n{context?.Invoke()}");
        return default;
    }

    private static HttpRequestMessage HubRequest(string? origin, string? cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, HubPath);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return request;
    }

    /// <summary>Signs in without a cookie container and returns the session cookie pair (<c>name=value</c>).</summary>
    private static async Task<string> SessionCookieAsync(SpacePulseApiFactory factory, SpacePulseApiFactory.TestUser user)
    {
        using var client = factory.CreateApiClient(handleCookies: false);
        using var login = await client.LoginAsync(user);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return login.Headers.GetValues("Set-Cookie").First().Split(';')[0];
    }

    /// <summary>.NET SignalR client over the in-memory test server: WebSockets only, no negotiate (design §6.1).</summary>
    private static HubConnection Connect(SpacePulseApiFactory factory, string? cookie, string? origin) =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, HubPath.TrimStart('/')), o =>
            {
                o.Transports = HttpTransportType.WebSockets;
                o.SkipNegotiation = true;
                o.WebSocketFactory = async (context, cancellationToken) =>
                {
                    var client = factory.Server.CreateWebSocketClient();
                    client.ConfigureRequest = request =>
                    {
                        if (origin is not null)
                        {
                            request.Headers.Origin = origin;
                        }

                        if (cookie is not null)
                        {
                            request.Headers.Cookie = cookie;
                        }
                    };
                    return await client.ConnectAsync(context.Uri, cancellationToken);
                };
            })
            .Build();
}
