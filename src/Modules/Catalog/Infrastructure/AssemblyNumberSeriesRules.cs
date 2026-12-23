using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

// Catalog's existing number grammar, not CRM's shorter/customer grammar.
// No allocation takes place here; database scope and locks belong to the writer.
internal sealed class AssemblyNumberPattern
{
    internal const long Maximum = 999_999_999_999;
    internal const long Exhausted = Maximum + 1;
    private const string Marker = "{NR}";
    private readonly string prefix;
    private readonly string suffix;
    internal string Pattern { get; }
    internal int Digits { get; }

    private AssemblyNumberPattern(string pattern, int digits, string prefix, string suffix) =>
        (Pattern, Digits, this.prefix, this.suffix) = (pattern, digits, prefix, suffix);

    internal static AssemblyNumberPattern Parse(string? input, int digits)
    {
        if (input is null || input.Length > 40 || digits is < 1 or > 12 ||
            input.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or '/' or '{' or '}')))
            throw Invalid();
        var pattern = input.ToUpperInvariant();
        var marker = pattern.IndexOf(Marker, StringComparison.Ordinal);
        if (marker < 0 || pattern.IndexOf(Marker, marker + Marker.Length, StringComparison.Ordinal) >= 0)
            throw Invalid();
        var prefix = pattern[..marker];
        var suffix = pattern[(marker + Marker.Length)..];
        // Use the existing CatalogNumber facade, including its 48-character
        // limit and leading character rule. The largest sequence must fit too.
        var widest = prefix + Maximum.ToString(CultureInfo.InvariantCulture) + suffix;
        if (CatalogNumber.Normalize(widest) != widest) throw Invalid();
        return new(pattern, digits, prefix, suffix);
    }

    internal string Format(long sequence)
    {
        if (sequence is < 1 or > Maximum) throw Invalid();
        return prefix + sequence.ToString("D" + Digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture) + suffix;
    }

    // Only the exact canonical round trip establishes a sequence. Nonmatching
    // old heads remain occupied by their existing unique immutable numbers.
    internal long? ExactSequence(string? number)
    {
        if (number is null || number.Length > 48 || number.Length <= prefix.Length + suffix.Length ||
            !number.StartsWith(prefix, StringComparison.Ordinal) || !number.EndsWith(suffix, StringComparison.Ordinal))
            return null;
        var digits = number.AsSpan(prefix.Length, number.Length - prefix.Length - suffix.Length);
        if (digits.Length > 12) return null;
        foreach (var digit in digits)
            if (!char.IsAsciiDigit(digit)) return null;
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
            value is >= 1 and <= Maximum && Format(value) == number ? value : null;
    }

    internal long Observe(long floor, string? number)
    {
        AssemblyNumberSeriesRules.CheckFloor(floor);
        return ExactSequence(number) is long sequence ? Math.Max(floor, sequence + 1) : floor;
    }
}

internal enum AssemblyNumberMode { Manual = 1, Automatic = 2 }
internal sealed record AssemblyNumberConfiguration(long Revision, AssemblyNumberMode Mode, AssemblyNumberPattern Pattern, long Next);
internal sealed record AssemblyNumberCandidate(long SettingsRevision, string Number, long? Sequence, long Next);

// Inputs are already scoped, trusted facts from the caller's future locked
// transaction. Neither the floor, historical maximum nor availability may
// be supplied by an HTTP client as authoritative evidence.
internal static class AssemblyNumberSeriesRules
{
    internal static void CheckFloor(long floor)
    {
        if (floor is < 1 or > AssemblyNumberPattern.Exhausted) throw Invalid();
    }

    private static void CheckMode(AssemblyNumberMode mode)
    {
        if (mode is not (AssemblyNumberMode.Manual or AssemblyNumberMode.Automatic)) throw Invalid();
    }

    // The historical maximum must be the exact match in the proposed pattern,
    // from all committed old/new heads under the same tenant/type lock.
    // Null requestedFirst means retain the floor, including exhaustion.
    internal static AssemblyNumberConfiguration Configure(long expectedRevision, long currentRevision,
        long floor, AssemblyNumberMode mode, string? pattern, int digits, long? requestedFirst, long? historicalMaximum)
    {
        CheckFloor(floor);
        CheckMode(mode);
        if (expectedRevision < 0 || currentRevision is < 0 or long.MaxValue ||
            (currentRevision == 0 && floor != 1) ||
            requestedFirst is < 1 or > AssemblyNumberPattern.Maximum ||
            historicalMaximum is < 1 or > AssemblyNumberPattern.Maximum) throw Invalid();
        if (expectedRevision != currentRevision || requestedFirst is long requested && requested < floor) throw Conflict();
        var format = AssemblyNumberPattern.Parse(pattern, digits);
        var next = Math.Max(floor, requestedFirst ?? floor);
        if (historicalMaximum is long historical) next = Math.Max(next, historical + 1);
        return new(currentRevision + 1, mode, format, next);
    }

    // No collision search, reservation, receipt acknowledgement or DB change.
    // In automatic mode an explicit nonempty request ID will be required for
    // original-edition idempotency; old manual clients may still omit it.
    internal static AssemblyNumberCandidate Preview(long revision, AssemblyNumberMode mode, AssemblyNumberPattern? pattern,
        long floor, string? inputNumber, Guid? requestId)
    {
        CheckFloor(floor);
        CheckMode(mode);
        if (revision < 0 || requestId == Guid.Empty ||
            (revision == 0 && (mode != AssemblyNumberMode.Manual || pattern is not null || floor != 1)) ||
            (revision > 0 && pattern is null)) throw Invalid();

        if (mode == AssemblyNumberMode.Manual)
        {
            var number = CatalogNumber.Normalize(inputNumber) ?? throw Invalid();
            return new(revision, number, null, pattern?.Observe(floor, number) ?? floor);
        }

        if (inputNumber is not null || requestId is null) throw Invalid();
        if (floor == AssemblyNumberPattern.Exhausted) throw Conflict();
        return new(revision, pattern!.Format(floor), floor, floor + 1);
    }
}
