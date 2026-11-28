using System.Globalization;

namespace SpacePulse.Modules.Bookings.Application;

/// <summary>
/// Strict request parsing (feat-002 design §3): times only as <c>yyyy-MM-ddTHH:mm:ss[.fff]Z</c>, integers only as
/// plain decimal digits; free text rejected when it contains control, bidi or zero-width characters or unpaired
/// surrogates (SR-BKG-13). Error messages never echo the submitted value (SR-BKG-07).
/// </summary>
internal static class RequestInput
{
    public const string TimeFormatMessage = "Must be a UTC time in the format yyyy-MM-ddTHH:mm:ss[.fff]Z";
    public const string RequiredMessage = "Is required";

    private static readonly string[] UtcFormats = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.fff'Z'"];

    public static bool TryParseUtc(string? value, out DateTimeOffset instant)
    {
        instant = default;
        return value is { Length: 20 or 24 }
            && value[^1] == 'Z'
            && DateTimeOffset.TryParseExact(value, UtcFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out instant);
    }

    /// <summary>Adds an error for <paramref name="field"/> unless <paramref name="value"/> is a strict UTC time.</summary>
    public static DateTimeOffset ParseUtcField(string? value, string field, Dictionary<string, string[]> errors)
    {
        if (value is null)
        {
            errors[field] = [RequiredMessage];
            return default;
        }

        if (!TryParseUtc(value, out var instant))
        {
            errors[field] = [TimeFormatMessage];
        }

        return instant;
    }

    /// <summary>Positive decimal integer without sign, whitespace, exponent or fraction (no overflow).</summary>
    public static bool TryParsePositiveInt(string? value, out int number)
    {
        number = 0;
        return !string.IsNullOrEmpty(value) && value.Length <= 10
            && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number)
            && number >= 1;
    }

    public static bool ContainsForbiddenCharacters(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    i++;
                    continue;
                }

                return true;
            }

            if (char.IsLowSurrogate(c) || char.IsControl(c) || IsInvisibleFormatting(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Validates optional free text: forbidden characters or more than <paramref name="maxLength"/> characters after
    /// trimming add an error; returns the trimmed text or <c>null</c> when empty.
    /// </summary>
    public static string? NormalizeText(string? value, string field, int maxLength, Dictionary<string, string[]> errors)
    {
        if (value is null)
        {
            return null;
        }

        if (ContainsForbiddenCharacters(value))
        {
            errors[field] = ["Contains characters that are not allowed"];
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            errors[field] = [string.Create(CultureInfo.InvariantCulture, $"Must be at most {maxLength} characters")];
            return null;
        }

        return trimmed.Length == 0 ? null : trimmed;
    }

    // Bidi controls U+202A–U+202E, U+2066–U+2069, U+200E/U+200F; zero-width U+200B–U+200D; BOM U+FEFF.
    private static bool IsInvisibleFormatting(char c) =>
        c is (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069') or '\u200E' or '\u200F' or (>= '\u200B' and <= '\u200D') or '\uFEFF';
}
