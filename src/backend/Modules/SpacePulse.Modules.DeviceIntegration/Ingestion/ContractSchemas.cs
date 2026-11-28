using System.Text.Json;
using Json.Schema;

namespace SpacePulse.Modules.DeviceIntegration.Ingestion;

/// <summary>
/// JSON Schemas of mqtt:status@v1 / mqtt:telemetry@v1, loaded from <c>contracts/schemas</c> in the output directory
/// (linked at build time from docs/architecture/contracts/schemas — single source). Loaded once per process.
/// </summary>
internal static class ContractSchemas
{
    public const string StatusFile = "mqtt-status-v1.schema.json";
    public const string TelemetryFile = "mqtt-telemetry-v1.schema.json";

    private static readonly Lazy<JsonSchema> StatusSchema = new(() => Load(StatusFile));
    private static readonly Lazy<JsonSchema> TelemetrySchema = new(() => Load(TelemetryFile));

    private static readonly EvaluationOptions Options = new()
    {
        RequireFormatValidation = true,
        OutputFormat = OutputFormat.Flag,
    };

    public static string Directory => Path.Combine(AppContext.BaseDirectory, "contracts", "schemas");

    public static JsonSchema Status => StatusSchema.Value;

    public static JsonSchema Telemetry => TelemetrySchema.Value;

    /// <summary>Forces loading at startup so a missing schema file fails fast.</summary>
    public static void EnsureLoaded()
    {
        _ = Status;
        _ = Telemetry;
    }

    public static bool IsValid(JsonSchema schema, JsonElement payload) => schema.Evaluate(payload, Options).IsValid;

    private static JsonSchema Load(string fileName)
    {
        var path = Path.Combine(Directory, fileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Contract schema '{fileName}' not found in output directory (expected {path}).", path);
        }

        return JsonSchema.FromText(File.ReadAllText(path));
    }
}
