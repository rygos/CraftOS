using System.Globalization;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

// These values describe syntax only. They neither reserve a number nor establish its history.
public sealed record PurchaseOrderNumber
{
    public string Value { get; }

    private PurchaseOrderNumber(string value) => Value = value;

    public static PurchaseOrderNumber Parse(string? value)
    {
        // Preserve the exact reference used for invoice matching. UBL and CII reserve NA.
        if (value is not { Length: > 0 and <= 32 } || !char.IsAsciiLetterOrDigit(value[0]) ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_')) ||
            value.Equals("NA", StringComparison.OrdinalIgnoreCase)) throw Invalid();
        return new(value);
    }

    public static PurchaseOrderNumber Format(string? pattern, int digits, long sequence, DateOnly orderDate) =>
        new(PurchasingNumberPattern.ForOrder(pattern, digits, orderDate).Format(sequence));

    public long? ExactSequence(string? pattern, int digits, DateOnly orderDate) =>
        PurchasingNumberPattern.ForOrder(pattern, digits, orderDate).ExactSequence(Value);
}

public sealed record SupplierMasterNumber
{
    public string Value { get; }

    private SupplierMasterNumber(string value) => Value = value;

    public static SupplierMasterNumber Parse(string? value) => new(SupplierRules.Number(value));

    public static SupplierMasterNumber Format(string? pattern, int digits, long sequence) =>
        new(PurchasingNumberPattern.ForSupplier(pattern, digits).Format(sequence));

    public long? ExactSequence(string? pattern, int digits) =>
        PurchasingNumberPattern.ForSupplier(pattern, digits).ExactSequence(Value);
}

internal sealed class PurchasingNumberPattern
{
    private const long Maximum = 999_999_999_999;
    private const string Marker = "{NR}";
    private const string Year = "{JJJJ}";
    private readonly string prefix;
    private readonly string suffix;
    private readonly int digits;

    private PurchasingNumberPattern(string pattern, int digits)
    {
        var marker = pattern.IndexOf(Marker, StringComparison.Ordinal);
        if (marker < 0 || marker != pattern.LastIndexOf(Marker, StringComparison.Ordinal) ||
            digits is < 1 or > 12) throw Invalid();
        prefix = pattern[..marker];
        suffix = pattern[(marker + Marker.Length)..];
        this.digits = digits;
    }

    private static string Pattern(string? input)
    {
        if (input is not { Length: > 0 and <= 40 } ||
            input.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_' or '-' or '/' or '{' or '}')))
            throw Invalid();
        return input.ToUpperInvariant();
    }

    internal static PurchasingNumberPattern ForOrder(string? input, int digits, DateOnly orderDate)
    {
        var pattern = Pattern(input);
        if (pattern.IndexOf(Year, StringComparison.Ordinal) != pattern.LastIndexOf(Year, StringComparison.Ordinal))
            throw Invalid();
        var dated = pattern.Replace(Year, SupplierRules.Date(orderDate).ToString("yyyy", CultureInfo.InvariantCulture));
        var result = new PurchasingNumberPattern(dated, digits);
        PurchaseOrderNumber.Parse(result.Format(Maximum));
        return result;
    }

    internal static PurchasingNumberPattern ForSupplier(string? input, int digits)
    {
        var result = new PurchasingNumberPattern(Pattern(input), digits);
        SupplierMasterNumber.Parse(result.Format(Maximum));
        return result;
    }

    internal string Format(long sequence)
    {
        if (sequence is < 1 or > Maximum) throw Invalid();
        return prefix + sequence.ToString("D" + digits.ToString(CultureInfo.InvariantCulture),
            CultureInfo.InvariantCulture) + suffix;
    }

    internal long? ExactSequence(string value)
    {
        // Fixed literal lengths keep numeric prefixes and suffixes unambiguous.
        var length = value.Length - prefix.Length - suffix.Length;
        if (length is < 1 or > 12) return null;
        return long.TryParse(value.AsSpan(prefix.Length, length), NumberStyles.None, CultureInfo.InvariantCulture,
            out var sequence) && sequence is >= 1 and <= Maximum && Format(sequence) == value ? sequence : null;
    }
}
