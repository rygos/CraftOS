using System.Globalization;
using CraftOS.CRM.Contracts.V1;

namespace CraftOS.CRM;

// CRM owns these formatting and exact historical-number rules. No database or allocation authority.
internal sealed class CrmNumberPattern
{
    internal const long MaxNumber = 999999999999;
    internal const long Exhausted = MaxNumber + 1;
    private const string Marker = "{NR}";
    private readonly string prefix;
    private readonly string suffix;
    internal string Pattern { get; }
    internal int Digits { get; }

    private CrmNumberPattern(string pattern, int digits, string prefix, string suffix) =>
        (Pattern, Digits, this.prefix, this.suffix) = (pattern, digits, prefix, suffix);

    internal static CrmNumberPattern Validate(string? input, int digits)
    {
        if (input is null || input.Length > 40 || digits is < 1 or > 12 ||
            input.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_' or '{' or '}')))
            throw CustomerRules.Invalid();
        var pattern = input.ToUpperInvariant();
        var location = pattern.IndexOf(Marker, StringComparison.Ordinal);
        if (location < 0 || pattern.IndexOf(Marker, location + Marker.Length, StringComparison.Ordinal) >= 0)
            throw CustomerRules.Invalid();
        var prefix = pattern[..location];
        var suffix = pattern[(location + Marker.Length)..];
        // Validate the widest possible number, not only today's small sequence.
        _ = CustomerRules.Number(prefix + MaxNumber.ToString(CultureInfo.InvariantCulture) + suffix);
        return new(pattern, digits, prefix, suffix);
    }

    internal string Format(long number)
    {
        if (number is < 1 or > MaxNumber) throw CustomerRules.Invalid();
        return prefix + number.ToString("D" + Digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + suffix;
    }

    // Only round-tripping exact canonical output of this pattern contributes to its starting floor.
    // Legacy values, aliases and foreign numbers remain reserved separately, never guessed as a sequence.
    internal long? ExactSequence(string? number)
    {
        if (number is null || number.Length > 32 || number.Length < prefix.Length + suffix.Length + 1 ||
            !number.StartsWith(prefix, StringComparison.Ordinal) || !number.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var value = number.AsSpan(prefix.Length, number.Length - prefix.Length - suffix.Length);
        if (value.Length > 12) return null;
        foreach (var c in value) if (!char.IsAsciiDigit(c)) return null;
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result) ||
            result is < 1 or > MaxNumber || Format(result) != number) return null;
        return result;
    }

    internal long Observe(long floor, string? number)
    {
        if (floor is < 1 or > Exhausted) throw CustomerRules.Invalid();
        return ExactSequence(number) is long sequence ? Math.Max(floor, sequence + 1) : floor;
    }

    // Configuration may never move backwards; exhaustion is a real state, not sequence wrap-around.
    internal static long Forward(long existingFloor, long requestedFirst)
    {
        if (existingFloor is < 1 or > Exhausted || requestedFirst is < 1 or > MaxNumber)
            throw CustomerRules.Invalid();
        if (requestedFirst < existingFloor) throw new CustomerException(CustomerError.Conflict);
        return requestedFirst;
    }
}
