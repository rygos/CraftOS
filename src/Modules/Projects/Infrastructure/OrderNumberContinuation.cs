using System.Globalization;
using CraftOS.CRM.Contracts.V1;

namespace CraftOS.Projects;

// Pure continuation calculation. Callers must supply only roots and sequence evidence
// from the same authorized company, within the existing order allocation lock.
public sealed class OrderNumberContinuation
{
    public const long Exhausted = OrderNumbers.MaxNumber + 1;

    private readonly string pattern;
    private readonly int digits;
    private readonly int fixedWidth;

    public OrderNumberContinuation(string? pattern, int digits)
    {
        this.pattern = OrderNumbers.Validate(pattern, digits, 1);
        this.digits = digits;
        fixedWidth = OrderNumbers.Format(this.pattern, 1, 1, new DateOnly(2000, 1, 1)).Length - 1;
    }

    // All non-serial tokens have fixed width, so even adjacent numeric tokens
    // have exactly one possible boundary; never guess a captured date or prefix.
    public long? Match(string? number)
    {
        if (number is null || !OrderNumbers.ValidNumber(number)) return null;
        var width = number.Length - fixedWidth;
        if (width < digits || width > 12) return null;

        var offset = 0;
        var year = 2000;
        var month = 1;
        long serial = 0;
        for (var i = 0; i < pattern.Length;)
        {
            if (pattern[i] != '{')
            {
                if (offset >= number.Length || pattern[i++] != number[offset++]) return null;
                continue;
            }

            var end = pattern.IndexOf('}', i);
            var token = pattern.AsSpan(i, end - i + 1);
            var count = token.SequenceEqual("{NR}") ? width : token.SequenceEqual("{JJJJ}") ? 4 : 2;
            if (offset + count > number.Length) return null;
            var part = number.AsSpan(offset, count);
            if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
            if (token.SequenceEqual("{NR}")) serial = value;
            else if (token.SequenceEqual("{JJJJ}"))
            {
                if (value is < 1 or > 9999) return null;
                year = (int)value;
            }
            else if (token.SequenceEqual("{JJ}")) year = 2000 + (int)value;
            else if (token.SequenceEqual("{MM}"))
            {
                if (value is < 1 or > 12) return null;
                month = (int)value;
            }
            else return null;
            offset += count;
            i = end + 1;
        }

        // Two-digit year is represented by 2000–2099 only for formatter comparison,
        // never as evidence of the original date. Sequence is globally monotonic.
        return offset == number.Length && serial is >= 1 and <= OrderNumbers.MaxNumber &&
            OrderNumbers.Format(pattern, digits, serial, new DateOnly(year, month, 1)) == number ? serial : null;
    }

    // A next-number floor, including the absorbing exhausted sentinel. No sequence
    // is reserved or issued here, and existing configured starts cannot be lowered.
    public static long InitialFloor(long configuredFirst, long lastAssignment, long lastOrigin)
    {
        if (configuredFirst is < 1 or > Exhausted ||
            lastAssignment is < 0 or > OrderNumbers.MaxNumber ||
            lastOrigin is < 0 or > OrderNumbers.MaxNumber)
            throw new CustomerException(CustomerError.Invalid);
        return Math.Max(configuredFirst, Math.Max(lastAssignment, lastOrigin) + 1);
    }

    // Fold one root at a time (or a bounded caller-owned page); no database query,
    // collision enumeration, or unbounded retained collection.
    public long Observe(long floor, string? number)
    {
        if (floor is < 1 or > Exhausted) throw new CustomerException(CustomerError.Invalid);
        var match = Match(number);
        return match.HasValue ? Math.Max(floor, match.Value + 1) : floor;
    }
}
