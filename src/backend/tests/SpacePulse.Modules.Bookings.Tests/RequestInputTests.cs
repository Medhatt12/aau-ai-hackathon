using SpacePulse.Modules.Bookings.Application;
using Xunit;

namespace SpacePulse.Modules.Bookings.Tests;

/// <summary>Strict request parsing (design §3) and SR-BKG-13 text rules.</summary>
public sealed class RequestInputTests
{
    [Theory]
    [InlineData("2026-12-02T09:00:00Z", true)]
    [InlineData("2026-12-02T09:00:00.000Z", true)]
    [InlineData("2026-12-02T09:00:00.5Z", false)]
    [InlineData("2026-12-02T09:00:00.000000Z", false)]
    [InlineData("2026-12-02T09:00:00+00:00", false)]
    [InlineData("2026-12-02T10:00:00+01:00", false)]
    [InlineData("2026-12-02T09:00:00", false)]
    [InlineData("2026-12-02T09:00:00.000z", false)]
    [InlineData(" 2026-12-02T09:00:00Z", false)]
    [InlineData("2026-12-02 09:00:00Z", false)]
    [InlineData("2026-02-30T09:00:00Z", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_strict_utc_z_timestamps_are_accepted(string? value, bool ok)
    {
        Assert.Equal(ok, RequestInput.TryParseUtc(value, out var instant));
        if (ok)
        {
            Assert.Equal(TimeSpan.Zero, instant.Offset);
            Assert.Equal(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), instant);
        }
    }

    [Theory]
    [InlineData("3", true)]
    [InlineData("12", true)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("+3", false)]
    [InlineData(" 3", false)]
    [InlineData("3.0", false)]
    [InlineData("1e3", false)]
    [InlineData("99999999999", false)]
    [InlineData("2147483648", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Attendees_must_be_a_plain_positive_integer(string? value, bool ok) =>
        Assert.Equal(ok, RequestInput.TryParsePositiveInt(value, out _));

    [Theory]
    [InlineData("Sprint review", false)]
    [InlineData("Café ☕ 😀", false)]
    [InlineData("<img src=x onerror=alert(1)>", false)]
    [InlineData("a\u0000b", true)]
    [InlineData("a\tb", true)]
    [InlineData("a\rb", true)]
    [InlineData("a\nb", true)]
    [InlineData("a\u007Fb", true)]
    [InlineData("a\u0085b", true)]
    [InlineData("\u202Aabc", true)]
    [InlineData("\u202Eabc", true)]
    [InlineData("\u2066x", true)]
    [InlineData("\u2069x", true)]
    [InlineData("\u200Ex", true)]
    [InlineData("\u200Fx", true)]
    [InlineData("\u200Bx", true)]
    [InlineData("\u200Dx", true)]
    [InlineData("\uFEFFx", true)]
    public void Forbidden_characters_are_detected(string value, bool forbidden) =>
        Assert.Equal(forbidden, RequestInput.ContainsForbiddenCharacters(value));

    [Fact]
    public void Unpaired_surrogates_are_forbidden_and_pairs_are_allowed()
    {
        // Built in code: attribute string literals cannot carry lone surrogates.
        Assert.True(RequestInput.ContainsForbiddenCharacters(new string(['a', '\uD800', 'b'])));
        Assert.True(RequestInput.ContainsForbiddenCharacters(new string(['a', '\uDC00', 'b'])));
        Assert.True(RequestInput.ContainsForbiddenCharacters(new string(['a', '\uD83D'])));
        Assert.True(RequestInput.ContainsForbiddenCharacters(new string(['\uDE00', '\uD83D'])));
        Assert.False(RequestInput.ContainsForbiddenCharacters(new string(['a', '\uD83D', '\uDE00'])));
    }

    [Fact]
    public void Text_is_trimmed_empty_becomes_null_and_length_is_checked_after_trim()
    {
        var errors = new Dictionary<string, string[]>();

        Assert.Equal("Sprint", RequestInput.NormalizeText("  Sprint  ", "title", 100, errors));
        Assert.Null(RequestInput.NormalizeText("   ", "title", 100, errors));
        Assert.Null(RequestInput.NormalizeText(null, "title", 100, errors));
        Assert.Equal(new string('x', 100), RequestInput.NormalizeText(" " + new string('x', 100) + " ", "title", 100, errors));
        Assert.Empty(errors);

        Assert.Null(RequestInput.NormalizeText(new string('x', 101), "title", 100, errors));
        Assert.True(errors.ContainsKey("title"));
    }
}
