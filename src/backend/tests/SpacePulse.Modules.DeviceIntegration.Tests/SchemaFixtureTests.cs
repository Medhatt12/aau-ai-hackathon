using System.Text.Json;
using SpacePulse.Modules.DeviceIntegration.Ingestion;
using Xunit;

namespace SpacePulse.Modules.DeviceIntegration.Tests;

/// <summary>Contract fixtures vs JSON Schemas (single source: docs/architecture/contracts).</summary>
public sealed class SchemaFixtureTests
{
    public static TheoryData<string> ValidFixtures() => new(Fixtures.All("mqtt-*-v1-valid-*.json").Where(IsStatusOrTelemetry));

    public static TheoryData<string> InvalidSchemaFixtures() => new(
    [
        "mqtt-status-v1-invalid-s01-online-no-capabilities.json",
        "mqtt-status-v1-invalid-s02-offline-reason-heartbeat.json",
        "mqtt-status-v1-invalid-s03-physical-with-sim.json",
        "mqtt-status-v1-invalid-s04-online-seq-zero.json",
        "mqtt-status-v1-invalid-s05-indicator-mode-off.json",
        "mqtt-telemetry-v1-invalid-i01-source-prefix-mismatch.json",
        "mqtt-telemetry-v1-invalid-i02-raw-audio-field.json",
        "mqtt-telemetry-v1-invalid-i03-occupancy-state-free.json",
        "mqtt-telemetry-v1-invalid-i04-no-body.json",
        "mqtt-telemetry-v1-invalid-i05-devicetime-offset.json",
        "mqtt-telemetry-v1-invalid-i11-people-band.json",
    ]);

    [Fact]
    public void Fixtures_and_schemas_are_copied_from_the_contracts_folder()
    {
        Assert.True(File.Exists(Path.Combine(ContractSchemas.Directory, ContractSchemas.StatusFile)));
        Assert.True(File.Exists(Path.Combine(ContractSchemas.Directory, ContractSchemas.TelemetryFile)));
        Assert.True(ValidFixtures().Count >= 7);
    }

    [Theory]
    [MemberData(nameof(ValidFixtures))]
    public void Valid_fixture_passes_its_schema(string fixture)
    {
        using var document = JsonDocument.Parse(Fixtures.Bytes(fixture));
        Assert.True(ContractSchemas.IsValid(SchemaFor(fixture), document.RootElement));
    }

    [Theory]
    [MemberData(nameof(InvalidSchemaFixtures))]
    public void Invalid_schema_fixture_fails_its_schema(string fixture)
    {
        using var document = JsonDocument.Parse(Fixtures.Bytes(fixture));
        Assert.False(ContractSchemas.IsValid(SchemaFor(fixture), document.RootElement));
    }

    private static bool IsStatusOrTelemetry(string name) =>
        name.StartsWith("mqtt-status-", StringComparison.Ordinal) || name.StartsWith("mqtt-telemetry-", StringComparison.Ordinal);

    private static Json.Schema.JsonSchema SchemaFor(string fixture) =>
        fixture.StartsWith("mqtt-status-", StringComparison.Ordinal) ? ContractSchemas.Status : ContractSchemas.Telemetry;
}
