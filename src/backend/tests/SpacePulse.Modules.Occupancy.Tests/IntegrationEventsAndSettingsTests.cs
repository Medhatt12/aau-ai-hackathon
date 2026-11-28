using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Events;
using SpacePulse.Modules.Occupancy.Application;
using SpacePulse.Modules.Occupancy.Contracts;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary>
/// In-process integration events (design §1.2): one scope per publish, sequential handlers, failures isolated and logged
/// without payload; plus the Occupancy options/settings (design §7, ARCH-DEC-ITER02-23).
/// </summary>
public sealed class IntegrationEventsAndSettingsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Publisher_runs_handlers_sequentially_in_one_scope_and_isolates_failures()
    {
        var log = new CallLog();
        var logs = new CapturedLogs();
        var services = new ServiceCollection()
            .AddLogging(b => b.AddProvider(logs))
            .AddSingleton(log)
            .AddScoped<ScopeMarker>()
            .AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, FirstHandler>()
            .AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, ThrowingHandler>()
            .AddScoped<IIntegrationEventHandler<RoomOccupancyUpdated>, LastHandler>()
            .AddIntegrationEvents();
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<IIntegrationEventPublisher>();
        var secret = new RoomOccupancyUpdated(new RoomOccupancyDto("PAYLOAD-MARKER", OccupancyState.Occupied, null, "SIMULATED", null, null), true);

        await publisher.PublishAsync(secret, Ct);
        await publisher.PublishAsync(secret, Ct);

        Assert.Equal(["first", "throwing", "last", "first", "throwing", "last"], log.Calls.Select(c => c.Name));
        Assert.Equal(log.Calls[0].Scope, log.Calls[2].Scope);   // one scope per publish ...
        Assert.NotEqual(log.Calls[0].Scope, log.Calls[3].Scope); // ... and a new one for the next publish
        var errors = logs.Entries.Where(e => e.StartsWith("Error", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, e =>
        {
            Assert.Contains("event=RoomOccupancyUpdated", e, StringComparison.Ordinal);
            Assert.Contains("error=InvalidOperationException", e, StringComparison.Ordinal);
            Assert.DoesNotContain("PAYLOAD-MARKER", e, StringComparison.Ordinal);
            Assert.DoesNotContain("handler secret", e, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Publisher_without_handlers_is_a_no_op()
    {
        await using var provider = new ServiceCollection().AddLogging().AddIntegrationEvents().BuildServiceProvider();

        await provider.GetRequiredService<IIntegrationEventPublisher>().PublishAsync(new object(), Ct);
    }

    [Fact]
    public async Task Settings_expose_the_stale_threshold_and_its_default()
    {
        await using var host = await OccupancyTestHost.CreateAsync(settings: new Dictionary<string, string?> { ["SpacePulse:Timers:StaleThresholdSeconds"] = "45" });

        var settings = host.Services.GetRequiredService<IOccupancySettings>();

        Assert.Equal(45, settings.StaleThresholdSeconds);
        Assert.Equal(30, settings.DefaultStaleThresholdSeconds);
    }

    [Theory]
    [InlineData("14", false)]
    [InlineData("15", true)]
    [InlineData("120", true)]
    [InlineData("121", false)]
    public void Stale_threshold_range_is_15_to_120(string value, bool valid)
    {
        var services = new ServiceCollection()
            .AddOptions<OccupancyTimerOptions>().Configure(o => o.StaleThresholdSeconds = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ValidateDataAnnotations().Services;
        using var provider = services.BuildServiceProvider();

        var read = () => provider.GetRequiredService<IOptions<OccupancyTimerOptions>>().Value;

        if (valid)
        {
            Assert.Equal(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture), read().StaleThresholdSeconds);
        }
        else
        {
            Assert.Contains("StaleThresholdSeconds", Assert.Throws<OptionsValidationException>(read).Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void Stale_sweep_interval_range_is_1_to_5(int value, bool valid)
    {
        var services = new ServiceCollection()
            .AddOptions<OccupancyOptions>().Configure(o => o.StaleSweepIntervalSeconds = value).ValidateDataAnnotations().Services;
        using var provider = services.BuildServiceProvider();

        var read = () => provider.GetRequiredService<IOptions<OccupancyOptions>>().Value;

        if (valid)
        {
            Assert.Equal(value, read().StaleSweepIntervalSeconds);
        }
        else
        {
            Assert.Throws<OptionsValidationException>(read);
        }
    }

    private sealed class CallLog
    {
        private readonly List<(string Name, Guid Scope)> calls = [];

        public List<(string Name, Guid Scope)> Calls => [.. calls];

        public void Add(string name, ScopeMarker scope) => calls.Add((name, scope.Id));
    }

    private sealed class ScopeMarker
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    private sealed class FirstHandler(CallLog log, ScopeMarker scope) : IIntegrationEventHandler<RoomOccupancyUpdated>
    {
        public async Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
        {
            await Task.Delay(20, cancellationToken); // a slow first handler must still finish before the next one starts
            log.Add("first", scope);
        }
    }

    private sealed class ThrowingHandler(CallLog log, ScopeMarker scope) : IIntegrationEventHandler<RoomOccupancyUpdated>
    {
        public Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
        {
            log.Add("throwing", scope);
            throw new InvalidOperationException("handler secret " + integrationEvent.Occupancy.RoomId);
        }
    }

    private sealed class LastHandler(CallLog log, ScopeMarker scope) : IIntegrationEventHandler<RoomOccupancyUpdated>
    {
        public Task HandleAsync(RoomOccupancyUpdated integrationEvent, CancellationToken cancellationToken)
        {
            log.Add("last", scope);
            return Task.CompletedTask;
        }
    }
}
