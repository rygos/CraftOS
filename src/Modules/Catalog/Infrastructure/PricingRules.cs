using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Catalog;

internal static class PricingRules
{
    internal const string Rule = "net-pack-v1";
    internal const int MaxLines = 50;
    internal static string Code(string? value) => value?.Length <= 16 ? CatalogRules.Number(value) : throw Invalid();
    internal static string Currency(string? value) => value is "EUR" or "CHF" or "GBP" or "USD" ? value : throw Invalid();
    internal static string Kind(string? value) => value is "sale" or "purchase" ? value : throw Invalid();
    internal static string Supplier(string kind, string? value) =>
        kind == "purchase" ? CatalogRules.Number(value) : value is null ? "" : throw Invalid();

    private static decimal Parse(string? text, int scale, decimal limit, bool allowZero)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 20 || !char.IsAsciiDigit(text[0]) ||
            !char.IsAsciiDigit(text[^1]) || text.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            (text.IndexOf('.') is var dot && dot >= 0 && text.Length - dot - 1 > scale) ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ||
            value >= limit || (value == 0 && !allowZero)) throw Invalid();
        return value;
    }

    internal static decimal Factor(string? value) => Parse(value, 6, 1_000_000m, false);
    internal static decimal Amount(string? value) => Parse(value, 4, 100_000_000m, false);
    internal static decimal Discount(string? value) => Parse(value ?? "0", 2, 100m, true);
    internal static string DecimalText(decimal value) => value.ToString("0.##############", CultureInfo.InvariantCulture);
    internal static DateOnly Date(DateOnly date) => date.Year is >= 1900 and <= 9998 ? date : throw Invalid();

    internal static decimal BaseQuantity(decimal factor, int quantity)
    {
        if (quantity is < 1 or > 1_000_000 || factor <= 0m || factor * quantity > 1_000_000m) throw Invalid();
        return factor * quantity;
    }

    internal static decimal Net(decimal amount, decimal discount) => amount * (100m - discount) / 100m;

    // Compare the unrounded ratios. The input limits keep each cross-product within 28 significant digits.
    internal static int Compare(decimal firstNet, decimal firstQuantity, decimal secondNet, decimal secondQuantity) =>
        (firstNet * secondQuantity).CompareTo(secondNet * firstQuantity);

    internal static PriceView View(PriceEdition edition, PriceBasis basis, PackUnit pack)
    {
        if (edition.Rule != Rule) throw Conflict();
        var quantity = BaseQuantity(pack.Factor, edition.Quantity);
        var net = Net(edition.Amount, edition.Discount);
        var price = decimal.Round(net / quantity, 14, MidpointRounding.ToEven);
        return new PriceView(edition.Id, edition.VariantId, edition.Kind, edition.Supplier.Length == 0 ? null : edition.Supplier,
            edition.Revision, edition.ValidFrom, basis.Currency, basis.Unit, pack.Code, DecimalText(pack.Factor),
            edition.Quantity, DecimalText(quantity), DecimalText(edition.Amount), DecimalText(edition.Discount),
            DecimalText(net), DecimalText(price), edition.Rule, edition.Reason, edition.ImportId, edition.OccurredAt);
    }
}
