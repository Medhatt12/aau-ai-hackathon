using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SpacePulse.Api.Tests.Infrastructure;
using SpacePulse.Api.Tests.Realtime;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using SpacePulse.Modules.DeviceIntegration.Jobs;
using Xunit;
using static SpacePulse.Api.Tests.Infrastructure.BookingKit;

namespace SpacePulse.Api.Tests.Energy;

/// <summary>
/// AT-01…AT-03 (feat-007-008 design §10): E1 sustainability KPIs (FacilityManager only, shape, empty state), E2 eco timers,
/// <c>RoomStatus.energy</c> on R4, and the end-to-end chain vacant telemetry → Eco command → ack → "Eco (confirmed)".
/// </summary>
public sealed class EnergyApiTests
{
    private const string E1 = "/api/v1/sustainability/today";
    private const string E2 = "/api/v1/settings/eco-timers";

    private static readonly string[] TopLevel =
    [
        "asOfUtc", "periodStartUtc", "timeZone", "ecoHours", "estimatedKwh", "estimatedCo2eKg", "powerDeltaKw",
        "emissionFactorKgPerKwh", "evidenceClasses", "roomHoursRecovered", "rooms", "ecoTimers",
    ];

    private static readonly string[] Forbidden = ["bookingId", "userId", "title", "displayName", "bookerDisplayName", "email"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AT01_E1_FacilityManager_gets_the_contract_shape_with_unrounded_zero_empty_state()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);

        using var response = await felix.GetAsync(E1, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(Ct);
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert.Equal(TopLevel, root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("2026-11-30T23:00:00.000Z", root.GetProperty("periodStartUtc").GetString()); // 00:00 Europe/Vienna
        Assert.Equal("Europe/Vienna", root.GetProperty("timeZone").GetString());
        Assert.Equal((0d, 0d, 0d), (root.GetProperty("ecoHours").GetDouble(), root.GetProperty("estimatedKwh").GetDouble(), root.GetProperty("estimatedCo2eKg").GetDouble()));
        Assert.Equal((0.5, 0.2), (root.GetProperty("powerDeltaKw").GetDouble(), root.GetProperty("emissionFactorKgPerKwh").GetDouble()));
        Assert.Equal(["SIMULATED"], root.GetProperty("evidenceClasses").EnumerateArray().Select(e => e.GetString()).ToArray());

        var recovered = root.GetProperty("roomHoursRecovered");
        Assert.Equal(["hours", "releasedBookings", "autoReleased", "releasedEarly"], recovered.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(0d, recovered.GetProperty("hours").GetDouble());

        var rooms = root.GetProperty("rooms").EnumerateArray().ToList();
        Assert.Equal(["Cygnus", "Lyra", "Nova", "Orion", "Polaris", "Vega"], rooms.Select(r => r.GetProperty("name").GetString()).ToArray()); // Atlas absent
        foreach (var room in rooms)
        {
            Assert.Equal(["roomId", "name", "powerDeltaKw", "ecoHours", "estimatedKwh", "evidenceClass", "energy"], room.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.Equal(0d, room.GetProperty("ecoHours").GetDouble());
            if (room.GetProperty("energy").ValueKind != JsonValueKind.Null)
            {
                Assert.Equal(RoomStatusHubTests.RoomEnergyProperties, room.GetProperty("energy").EnumerateObject().Select(p => p.Name).ToArray());
            }
        }

        Assert.Equal(["ecoVacantDelaySeconds", "ecoMinIntervalSeconds", "ecoLookaheadSeconds", "overrides"], root.GetProperty("ecoTimers").EnumerateObject().Select(p => p.Name).ToArray());
        foreach (var name in Forbidden)
        {
            Assert.DoesNotContain("\"" + name + "\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AT01_E1_Employee_gets_403_and_anonymous_401()
    {
        using var factory = new SpacePulseApiFactory();
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var anonymous = factory.CreateApiClient();

        using (var forbidden = await emma.GetAsync(E1, Ct))
        {
            await forbidden.AssertProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using var unauthenticated = await anonymous.GetAsync(E1, Ct);
        await unauthenticated.AssertProblemAsync(HttpStatusCode.Unauthorized, "auth.required");
    }

    [Fact]
    public async Task E2_any_role_gets_defaults_without_overrides()
    {
        using var factory = new SpacePulseApiFactory();
        foreach (var user in new[] { SpacePulseApiFactory.Emma, SpacePulseApiFactory.Felix })
        {
            using var client = await factory.SignInAsync(user);
            using var response = await client.GetAsync(E2, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.ReadJsonAsync();
            Assert.Equal(
                (600, 300, 900, 0),
                (json.GetProperty("ecoVacantDelaySeconds").GetInt32(), json.GetProperty("ecoMinIntervalSeconds").GetInt32(), json.GetProperty("ecoLookaheadSeconds").GetInt32(), json.GetProperty("overrides").GetArrayLength()));
        }
    }

    [Fact]
    public async Task E2_demo_timers_are_reported_as_overrides()
    {
        using var factory = new SpacePulseApiFactory
        {
            Settings = new Dictionary<string, string?> { ["SpacePulse:Timers:EcoVacantDelaySeconds"] = "60", ["SpacePulse:Timers:EcoMinIntervalSeconds"] = "60" },
        };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);

        using var response = await emma.GetAsync(E2, Ct);
        var json = await response.ReadJsonAsync();

        Assert.Equal((60, 60), (json.GetProperty("ecoVacantDelaySeconds").GetInt32(), json.GetProperty("ecoMinIntervalSeconds").GetInt32()));
        Assert.Equal(["ecoVacantDelaySeconds", "ecoMinIntervalSeconds"], json.GetProperty("overrides").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Fact]
    public async Task AT02_R4_carries_energy_for_device_fed_rooms_and_null_for_Atlas()
    {
        using var factory = new SpacePulseApiFactory { Time = new TestClock(Now) };
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);

        // Fresh stack: occupancy Unknown ⇒ startup decision Comfort (SensorUnknown) within about a second.
        var orion = await WaitForEnergyAsync(emma, "orion", _ => true);
        Assert.Equal(RoomStatusHubTests.RoomEnergyProperties, orion.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(
            ("Comfort", "SensorUnknown", "SIMULATED"),
            (orion.GetProperty("mode").GetString(), orion.GetProperty("reason").GetString(), orion.GetProperty("evidenceClass").GetString()));
        Assert.Equal(JsonValueKind.Null, orion.GetProperty("nextBookingStartUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await RoomAsync(emma, "atlas")).GetProperty("energy").ValueKind);
    }

    [Fact]
    public async Task AT03_vacant_telemetry_leads_to_an_Eco_command_and_its_ack_to_Eco_confirmed_on_the_board_and_in_E1()
    {
        var clock = new TestClock(Now);
        var transport = new RecordingTransport();
        using var factory = new SpacePulseApiFactory
        {
            Time = clock,
            Settings = new Dictionary<string, string?> { ["SpacePulse:Timers:EcoVacantDelaySeconds"] = "30", ["SpacePulse:Timers:EcoMinIntervalSeconds"] = "30" },
            ConfigureServices = services =>
            {
                services.RemoveAll<IMqttPublishTransport>();
                services.AddSingleton<IMqttPublishTransport>(transport);
            },
        };
        factory.Mqtt.IsConnectedAndSubscribed = true;
        using var emma = await factory.SignInAsync(SpacePulseApiFactory.Emma);
        using var felix = await factory.SignInAsync(SpacePulseApiFactory.Felix);
        var device = new AckingDevice(factory, clock);

        // Startup Comfort command (fail-safe) is published to sim-orion-01 and acknowledged.
        var comfort = await transport.WaitForAsync("sim-orion-01", "comfort");
        await device.AckAsync(comfort, "comfort");
        await WaitForEnergyAsync(emma, "orion", e => e.GetProperty("state").GetString() == "Confirmed");

        // Vacant (kept fresh below the 30 s stale threshold) for D = 30 s ⇒ Eco command.
        var feed = new DeviceFeed(factory, clock);
        Assert.True((await feed.SendAsync("orion", "vacant")).Accepted);
        await WaitForEnergyAsync(emma, "orion", e => e.GetProperty("reason").GetString() == "VacantWaiting");
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.True((await feed.SendAsync("orion", "vacant")).Accepted);
        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True((await feed.SendAsync("orion", "vacant")).Accepted);

        var eco = await transport.WaitForAsync("sim-orion-01", "eco");
        Assert.Equal(("setIndicatorMode", 1, "rule"), (eco.GetProperty("type").GetString(), eco.GetProperty("attempt").GetInt32(), eco.GetProperty("trigger").GetString()));
        var pending = await WaitForEnergyAsync(emma, "orion", e => e.GetProperty("mode").GetString() == "Eco");
        Assert.Equal(("Pending", "VacantNoBookingSoon"), (pending.GetProperty("state").GetString(), pending.GetProperty("reason").GetString()));

        clock.Advance(TimeSpan.FromSeconds(1));
        var confirmedAt = clock.GetUtcNow();
        await device.AckAsync(eco, "eco");
        var confirmed = await WaitForEnergyAsync(emma, "orion", e => e.GetProperty("mode").GetString() == "Eco" && e.GetProperty("state").GetString() == "Confirmed");
        Assert.Equal(Iso(confirmedAt), confirmed.GetProperty("confirmedAtUtc").GetString());
        Assert.DoesNotContain(transport.Sent, s => s.Topic.Contains("atlas", StringComparison.Ordinal));

        // E1: the confirmed Eco interval accrues until asOf (20 s ⇒ 20/3600 h; × 0.5 kW).
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.True((await feed.SendAsync("orion", "vacant")).Accepted);
        using var response = await felix.GetAsync(E1, Ct);
        var kpi = await response.ReadJsonAsync();
        var orionKpi = kpi.GetProperty("rooms").EnumerateArray().Single(r => r.GetProperty("roomId").GetString() == "orion");
        Assert.Equal(20d / 3600, orionKpi.GetProperty("ecoHours").GetDouble(), 9);
        Assert.Equal(20d / 3600 * 0.5, kpi.GetProperty("estimatedKwh").GetDouble(), 9);
        Assert.Equal("Eco", orionKpi.GetProperty("energy").GetProperty("mode").GetString());
    }

    private static async Task<JsonElement> RoomAsync(HttpClient client, string roomId)
    {
        using var response = await client.GetAsync("/api/v1/rooms/status", Ct);
        var snapshot = await response.ReadJsonAsync();
        return snapshot.GetProperty("rooms").EnumerateArray().Single(r => r.GetProperty("roomId").GetString() == roomId);
    }

    /// <summary>Polls R4 until the room's <c>energy</c> is an object matching <paramref name="predicate"/>.</summary>
    private static async Task<JsonElement> WaitForEnergyAsync(HttpClient client, string roomId, Func<JsonElement, bool> predicate, int timeoutSeconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
        JsonElement energy;
        do
        {
            energy = (await RoomAsync(client, roomId)).GetProperty("energy");
            if (energy.ValueKind == JsonValueKind.Object && predicate(energy))
            {
                return energy;
            }

            await Task.Delay(100, Ct);
        }
        while (DateTime.UtcNow < deadline);

        Assert.Fail($"energy of {roomId} did not reach the expected state within {timeoutSeconds} s: {energy}");
        return default;
    }

    /// <summary>Captures outgoing MQTT publishes (replaces the broker transport; the real publisher still builds + validates).</summary>
    private sealed class RecordingTransport : IMqttPublishTransport
    {
        private readonly ConcurrentQueue<(string Topic, byte[] Payload)> sent = new();

        public IReadOnlyList<(string Topic, byte[] Payload)> Sent => sent.ToArray();

        public Task<bool> PublishAsync(string topic, byte[] payload, CancellationToken cancellationToken)
        {
            sent.Enqueue((topic, payload));
            return Task.FromResult(true);
        }

        public async Task<JsonElement> WaitForAsync(string deviceId, string mode)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                foreach (var (topic, payload) in Sent)
                {
                    using var document = JsonDocument.Parse(payload);
                    var root = document.RootElement;
                    if (topic == $"spacepulse/v1/aau/devices/{deviceId}/cmd" && root.GetProperty("params").GetProperty("mode").GetString() == mode)
                    {
                        return root.Clone();
                    }
                }

                await Task.Delay(50, Ct);
            }

            Assert.Fail($"No {mode} command for {deviceId}; sent: {string.Join(" | ", Sent.Select(s => Encoding.UTF8.GetString(s.Payload)))}");
            return default;
        }
    }

    /// <summary>Simulated indicator: valid <c>mqtt:ack@v1</c> messages injected through <see cref="IDeviceMessageSink"/>.</summary>
    private sealed class AckingDevice(SpacePulseApiFactory factory, TestClock clock)
    {
        private readonly Guid boot = Guid.NewGuid();
        private long seq;

        public async Task AckAsync(JsonElement command, string mode)
        {
            var payload = new JsonObject
            {
                ["schemaVersion"] = "1.0",
                ["messageId"] = Guid.NewGuid().ToString(),
                ["deviceId"] = "sim-orion-01",
                ["roomId"] = "orion",
                ["source"] = "simulated",
                ["softwareVersion"] = "sim-0.1.0+presence@sim",
                ["bootId"] = boot.ToString(),
                ["seq"] = ++seq,
                ["deviceTime"] = Iso(clock.GetUtcNow()),
                ["timeSynced"] = true,
                ["commandId"] = command.GetProperty("commandId").GetString(),
                ["attempt"] = command.GetProperty("attempt").GetInt32(),
                ["result"] = "completed",
                ["indicatorMode"] = mode,
            };
            var result = await factory.Services.GetRequiredService<IDeviceMessageSink>().HandleAsync(
                new DeviceMessage("spacepulse/v1/aau/devices/sim-orion-01/ack", Encoding.UTF8.GetBytes(payload.ToJsonString())),
                Ct);
            Assert.True(result.Accepted, result.RejectReason);
        }
    }
}
