namespace SpacePulse.BuildingBlocks;

/// <summary>DEC-003: single organization. The value is a seam only (never exposed on the wire, no tenant filtering).</summary>
public static class Organization
{
    public static readonly Guid DefaultId = new("5b0c3c1e-7d0a-4e57-9a3f-6a1d0c2e9b11");

    /// <summary>MQTT topic segment <c>{orgId}</c> (seed-data.md §1).</summary>
    public const string MqttOrgId = "aau";
}
