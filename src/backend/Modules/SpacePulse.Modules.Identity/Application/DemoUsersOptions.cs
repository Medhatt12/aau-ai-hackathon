using Microsoft.Extensions.Options;
using SpacePulse.BuildingBlocks.Security;

namespace SpacePulse.Modules.Identity.Application;

/// <summary>One configured demo user: <c>SpacePulse:DemoUsers:{i}:{Email,DisplayName,Role,Password}</c>.</summary>
internal sealed class DemoUserOptions
{
    public string? Email { get; set; }

    public string? DisplayName { get; set; }

    public string? Role { get; set; }

    public string? Password { get; set; }
}

internal sealed class DemoUsersOptions
{
    public const string SectionName = "SpacePulse:DemoUsers";

    public List<DemoUserOptions> Users { get; } = [];
}

/// <summary>
/// ADR-0007: the app refuses to start when a configured user has no password (or is otherwise incomplete).
/// Messages reference config keys only — never emails, names or passwords.
/// </summary>
internal sealed class DemoUsersOptionsValidator : IValidateOptions<DemoUsersOptions>
{
    public ValidateOptionsResult Validate(string? name, DemoUsersOptions options)
    {
        var failures = new List<string>();
        if (options.Users.Count == 0)
        {
            failures.Add($"{DemoUsersOptions.SectionName} must configure at least one demo user.");
        }

        var emails = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < options.Users.Count; i++)
        {
            var user = options.Users[i];
            var prefix = $"{DemoUsersOptions.SectionName}:{i}";
            if (string.IsNullOrWhiteSpace(user.Email) || !user.Email.Contains('@', StringComparison.Ordinal))
            {
                failures.Add($"{prefix}:Email is required and must be an e-mail address.");
            }
            else if (!emails.Add(Domain.User.NormalizeEmail(user.Email)))
            {
                failures.Add($"{prefix}:Email is configured more than once.");
            }

            if (string.IsNullOrWhiteSpace(user.DisplayName))
            {
                failures.Add($"{prefix}:DisplayName is required.");
            }

            if (user.Role is null || !Roles.All.Contains(user.Role))
            {
                failures.Add($"{prefix}:Role must be one of: {string.Join(", ", Roles.All)}.");
            }

            if (string.IsNullOrEmpty(user.Password))
            {
                failures.Add($"{prefix}:Password is required (set env var SpacePulse__DemoUsers__{i}__Password).");
            }
            else if (!SecretPolicy.IsAcceptable(user.Password))
            {
                failures.Add(SecretPolicy.FailureMessage($"{prefix}:Password"));
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
