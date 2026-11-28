using Microsoft.Extensions.Options;

namespace SpacePulse.Host.Security;

/// <summary><c>SpacePulse:Security:*</c> (ADR-0007 + revision note).</summary>
public sealed class SecurityOptions
{
    public const string SectionName = "SpacePulse:Security";

    public const string CookieName = "__Host-spacepulse";
    public const string InsecureDevCookieName = "spacepulse";

    /// <summary>Required. Absolute origin (scheme://host[:port], no path / trailing slash); exact compare with <c>Origin</c>.</summary>
    public string? AllowedOrigin { get; set; }

    /// <summary>Development-only fallback: cookie <c>spacepulse</c> without <c>Secure</c>. Startup fails if set outside Development.</summary>
    public bool InsecureDevCookie { get; set; }

    /// <summary>Trust <c>X-Forwarded-For</c> from the reverse proxy (nginx) so the login rate limit partitions per client IP.</summary>
    public bool TrustForwardedHeaders { get; set; }

    /// <summary>
    /// SEC-02: CIDR networks of trusted reverse proxies (e.g. <c>10.89.10.0/24</c>). Required (non-empty) when
    /// <see cref="TrustForwardedHeaders"/> is true; <c>X-Forwarded-For</c> from any other peer is ignored.
    /// </summary>
    public List<string> KnownProxyNetworks { get; } = [];

    /// <summary>Login attempts per minute per client IP (ADR-0007: 5).</summary>
    public int LoginPermitsPerMinute { get; set; } = 5;

    /// <summary>SR-BKG-11: state-changing API calls (B1, B4) per minute per user, combined.</summary>
    public int UserWritePermitsPerMinute { get; set; } = 20;

    /// <summary>SR-BKG-11: read API calls (R2, R3, B2, B3) per minute per user.</summary>
    public int UserReadPermitsPerMinute { get; set; } = 120;

    /// <summary>SR-BKG-12: maximum request body size for <c>/api/*</c> in bytes (16 KB).</summary>
    public int MaxApiRequestBodyBytes { get; set; } = 16 * 1024;
}

internal sealed class SecurityOptionsValidator(IHostEnvironment environment) : IValidateOptions<SecurityOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityOptions options)
    {
        var failures = new List<string>();
        if (!IsValidOrigin(options.AllowedOrigin))
        {
            failures.Add($"{SecurityOptions.SectionName}:AllowedOrigin is required and must be an absolute http(s) origin without path or trailing slash (e.g. http://localhost:8080).");
        }

        if (options.InsecureDevCookie && !environment.IsDevelopment())
        {
            failures.Add($"{SecurityOptions.SectionName}:InsecureDevCookie is only allowed when ASPNETCORE_ENVIRONMENT=Development.");
        }

        if (options.LoginPermitsPerMinute is < 1 or > 1000)
        {
            failures.Add($"{SecurityOptions.SectionName}:LoginPermitsPerMinute must be between 1 and 1000.");
        }

        if (options.UserWritePermitsPerMinute is < 1 or > 100_000)
        {
            failures.Add($"{SecurityOptions.SectionName}:UserWritePermitsPerMinute must be between 1 and 100000.");
        }

        if (options.UserReadPermitsPerMinute is < 1 or > 100_000)
        {
            failures.Add($"{SecurityOptions.SectionName}:UserReadPermitsPerMinute must be between 1 and 100000.");
        }

        if (options.MaxApiRequestBodyBytes is < 1024 or > 1024 * 1024)
        {
            failures.Add($"{SecurityOptions.SectionName}:MaxApiRequestBodyBytes must be between 1024 and 1048576.");
        }

        if (options.TrustForwardedHeaders)
        {
            if (options.KnownProxyNetworks.Count == 0)
            {
                failures.Add($"{SecurityOptions.SectionName}:KnownProxyNetworks must list at least one CIDR network when TrustForwardedHeaders=true (e.g. SpacePulse__Security__KnownProxyNetworks__0=10.89.10.0/24).");
            }

            for (var i = 0; i < options.KnownProxyNetworks.Count; i++)
            {
                if (!System.Net.IPNetwork.TryParse(options.KnownProxyNetworks[i], out _))
                {
                    failures.Add($"{SecurityOptions.SectionName}:KnownProxyNetworks:{i} must be a CIDR network (e.g. 10.89.10.0/24).");
                }
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    internal static bool IsValidOrigin(string? origin) =>
        !string.IsNullOrWhiteSpace(origin)
        && Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.Ordinal);
}
