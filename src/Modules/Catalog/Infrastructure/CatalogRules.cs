using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

internal static class CatalogRules
{
    internal static string Text(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl)) throw Invalid();
        return value.Trim();
    }

    internal static string Number(string? value)
    {
        var key = Text(value, 48);
        if (!char.IsAsciiLetterOrDigit(key[0]) || key.Any(c => !char.IsAsciiLetterOrDigit(c) &&
            c is not ('.' or '_' or '-' or '/'))) throw Invalid();
        return key.ToUpperInvariant();
    }

    internal static string FeatureValue(string kind, string? input)
    {
        var text = Text(input, 300);
        if (kind == "text") return text;
        if (kind == "boolean" && text is "true" or "false") return text;
        if (kind == "decimal" && text.Length <= 24 && char.IsAsciiDigit(text[^1]) &&
            decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var value)) return value.ToString("0.########################", CultureInfo.InvariantCulture);
        throw Invalid();
    }

    internal static string Payload(string? input, int limit)
    {
        var value = Text(input, limit);
        if (input != value || value.Any(c => c is < '!' or > '~')) throw Invalid();
        return value;
    }

    internal static string? Lot(string? input) => input is null ? null : Text(input, 64);

    internal static SupplyCode[] Suppliers(SupplyCode[]? input)
    {
        if (input is null) return [];
        if (input.Length > 64 || input.Any(s => s is null)) throw Invalid();
        var result = input.Select(s => new SupplyCode(Number(s.Supplier), Number(s.Number))).ToArray();
        if (result.Select(s => s.Supplier).Distinct().Count() != result.Length) throw Invalid();
        return result;
    }

    internal static void ValidateLink(Guid source, Guid target, string? kind)
    {
        if (target == Guid.Empty || target == source || kind is not ("alternative" or "replacement")) throw Invalid();
    }
}
