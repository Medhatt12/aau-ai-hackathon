using SpacePulse.Modules.Occupancy.Contracts;
using SpacePulse.Modules.Occupancy.Domain;
using Xunit;

namespace SpacePulse.Modules.Occupancy.Tests;

/// <summary>US-034-AC1…AC4 at module level (FEAT-014 design §3, ARCH-DEC-ITER03-8/9): latest noise per room, memory only.</summary>
public sealed class NoiseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(44.9, NoiseLevel.Quiet)]
    [InlineData(45.0, NoiseLevel.Normal)]
    [InlineData(60.0, NoiseLevel.Normal)]
    [InlineData(60.1, NoiseLevel.Noisy)]
    public void Classify_boundaries_follow_PO_DEC_ITER03_4(double levelDbA, NoiseLevel expected) =>
        Assert.Equal(expected, NoiseClassifier.Classify(levelDbA));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Latest_value_is_kept_with_calibrated_flag_and_publishes_RoomNoiseUpdated(bool calibrated)
    {
        await using var host = await OccupancyTestHost.CreateAsync();
        var now = host.Time.GetUtcNow();

        await host.Ingestion.RecordNoiseAsync(new NoiseObservation("sim-orion-01", "orion", 35.0, calibrated, now), Ct);

        Assert.Equal(new RoomNoiseDto("orion", NoiseLevel.Quiet, 35.0, calibrated, now), host.Queries.GetNoise("orion"));
        Assert.Equal([new RoomNoiseUpdated("orion")], host.Events.Noise);
        Assert.Empty(host.Events.All); // no occupancy event, no DB row (memory only)
        Assert.Empty(await host.RowsAsync());
    }

    [Fact]
    public async Task Unknown_strictly_after_60_s_and_the_sweeper_pushes_the_transition_once()
    {
        // US-034-AC4 (boundary 60 s), ARCH-DEC-ITER03-9.
        await using var host = await OccupancyTestHost.CreateAsync();
        var received = host.Time.GetUtcNow();
        await host.Ingestion.RecordNoiseAsync(new NoiseObservation("sim-orion-01", "orion", 70.0, false, received), Ct);

        host.Time.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(NoiseLevel.Noisy, host.Queries.GetNoise("orion").Level);
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));

        host.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(new RoomNoiseDto("orion", NoiseLevel.Unknown, null, null, received), host.Queries.GetNoise("orion"));
        Assert.Equal(1, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Equal(2, host.Events.Noise.Count); // value + exactly one Unknown transition

        // The next value resets the flag: known again, and a later expiry is pushed again.
        await host.Ingestion.RecordNoiseAsync(new NoiseObservation("sim-orion-01", "orion", 50.0, false, host.Time.GetUtcNow()), Ct);
        Assert.Equal(NoiseLevel.Normal, host.Queries.GetNoise("orion").Level);
        host.Time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(1, await host.Sweeper.RunOnceAsync(Ct));
        Assert.Equal(4, host.Events.Noise.Count);
    }

    [Fact]
    public async Task Rooms_without_value_or_sensor_are_Unknown_never_Quiet_and_foreign_devices_are_ignored()
    {
        await using var host = await OccupancyTestHost.CreateAsync();

        await host.Ingestion.RecordNoiseAsync(new NoiseObservation("sim-atlas-01", "atlas", 30.0, true, host.Time.GetUtcNow()), Ct);
        await host.Ingestion.RecordNoiseAsync(new NoiseObservation("sim-other-01", "vega", 30.0, true, host.Time.GetUtcNow()), Ct);

        Assert.Equal(new RoomNoiseDto("atlas", NoiseLevel.Unknown, null, null, null), host.Queries.GetNoise("atlas"));
        Assert.Equal(new RoomNoiseDto("vega", NoiseLevel.Unknown, null, null, null), host.Queries.GetNoise("vega"));
        Assert.Empty(host.Events.Noise);
        Assert.Equal(0, await host.Sweeper.RunOnceAsync(Ct)); // never-received noise is not "transitioned"
    }
}
