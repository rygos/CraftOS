using System.Globalization;

namespace CraftOS.Automation;

public static class NumberRules
{
    public static string? Prefix(string? input)
    {
        if (input is null || input.Any(char.IsControl)) return null;
        var prefix = input.Trim();
        if (prefix.Length is 0 or > 16 || !char.IsAsciiLetter(prefix[0])
            || prefix.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return null;
        return prefix.ToUpperInvariant();
    }

    public static string? Format(string prefix, long sequence, string separator = "-", int digits = 6) =>
        sequence is < 1 or > 999_999_999 || Prefix(prefix) != prefix
            || separator is not ("-" or ".") || digits is < 1 or > 9
            ? null : prefix + separator + sequence.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
}
