namespace SpacePulse.BuildingBlocks.Security;

/// <summary>
/// SEC-01: minimum quality for configured secrets (demo user passwords, MQTT backend password).
/// Startup fails when a secret is too short or is a known placeholder. Callers report the config key only.
/// </summary>
public static class SecretPolicy
{
    public const int MinimumLength = 12;

    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        string.Empty,
        "changeme",
        "change-me",
        "change_me",
        "changeit",
        "password",
        "password123",
        "passw0rd",
        "secret",
        "example",
        "<set-me>",
        "set-me",
        "<changeme>",
        "<change-me>",
        "<password>",
        "<secret>",
        "todo",
        "default",
        "admin",
        "test",
    };

    /// <summary>True when <paramref name="secret"/> is at least <see cref="MinimumLength"/> characters and not a placeholder.</summary>
    public static bool IsAcceptable(string? secret) =>
        secret is not null
        && secret.Length >= MinimumLength
        && !Placeholders.Contains(secret.Trim());

    /// <summary>Failure message that names the config key only (never the value).</summary>
    public static string FailureMessage(string configKey) =>
        $"{configKey} must be at least {MinimumLength} characters and must not be a placeholder value.";
}
