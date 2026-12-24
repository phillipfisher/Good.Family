using System.Text.RegularExpressions;

namespace Good.Family.Core;

/// <summary>Stable catalog identifiers. They are independent of names and of OS package identifiers.</summary>
public static partial class GameIds
{
    public const int MaxLength = 80;

    [GeneratedRegex("^[a-z][a-z0-9]*(?:-[a-z0-9]+)*\\z")]
    private static partial Regex Pattern();

    public static bool IsValid(string? id) => id is { Length: > 0 and <= MaxLength } && Pattern().IsMatch(id);

    public static string Require(string? id) =>
        IsValid(id) ? id! : throw new ArgumentException("A game ID must be lowercase kebab-case.", nameof(id));
}

/// <summary>PINs are casual household controls: optional, numeric, any length, stored as readable text.</summary>
public static class PinRules
{
    public const int MaxLength = 64;

    public static bool IsValid(string? pin) =>
        string.IsNullOrEmpty(pin) || (pin.Length <= MaxLength && pin.All(char.IsAsciiDigit));

    /// <summary>Empty means "no PIN". Leading zeros are significant.</summary>
    public static string? Normalize(string? pin)
    {
        if (string.IsNullOrEmpty(pin))
        {
            return null;
        }

        return IsValid(pin) ? pin : throw new ArgumentException("A PIN can contain only the digits 0-9.", nameof(pin));
    }
}

public static class ProfileRules
{
    public const int MaxNameLength = 60;
    public const string DefaultName = "Player";

    public static string NormalizeName(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length is 0 or > MaxNameLength || trimmed.Any(char.IsControl))
        {
            throw new ArgumentException($"A name needs 1 to {MaxNameLength} characters.", nameof(name));
        }

        return trimmed;
    }

    /// <summary>A daily allowance is unlimited (null) or between zero and 24 hours.</summary>
    public static TimeSpan? RequireAllowance(TimeSpan? value) =>
        value is null || (value >= TimeSpan.Zero && value <= TimeSpan.FromHours(24))
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "A daily limit must be between 0 and 24 hours.");
}
