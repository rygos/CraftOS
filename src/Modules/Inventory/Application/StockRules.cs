using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Inventory.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Inventory;

public sealed record ArticleMark(Guid Id, Guid VariantId, string? Serial, string? Batch);

public sealed class StockArticles(IProductCatalog catalog)
{
    public async Task<ArticleMark> Identify(Guid tenant, ScanPlace scan, CancellationToken ct)
    {
        var match = await catalog.Identify(tenant, new Scan(scan.Kind, scan.Code), null, ct);
        var label = match.Label;
        return new ArticleMark(label.Id, label.VariantId, label.Serial, label.Batch);
    }

    public async Task VerifySupplier(Guid tenant, StockArticle item, string number, CancellationToken ct)
    {
        var product = await catalog.Read(tenant, item.ProductId, ct);
        if (!product.Variants.Any(v => v.Id == item.VariantId && !v.Retired) ||
            !product.Suppliers.Any(s => s.Supplier == number)) throw Invalid();
    }

    public async Task<StockArticle> Select(Guid tenant, Guid id, Guid variantId, CancellationToken ct)
    {
        if (id == Guid.Empty || variantId == Guid.Empty) throw Invalid();
        var view = await catalog.Read(tenant, id, ct);
        var variant = view.Variants.SingleOrDefault(v => v.Id == variantId && v.ProductId == id && !v.Retired)
            ?? throw Invalid();
        return new(id, variantId, view.Product.Number, view.Product.Name, variant.Code);
    }
}

public static class StockRules
{
    public const decimal Maximum = 999_999_999.999999m;
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static string Number(string? value) => CatalogNumber.Normalize(value) ?? throw Invalid();

    public static string Text(string? value, int limit = 300) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl)
        ? value.Trim().Normalize() : throw Invalid();

    public static string Unit(string? value)
    {
        var unit = Text(value, 16).ToUpperInvariant();
        return unit != "EUR" && unit.Length <= 16 ? unit : throw Invalid();
    }

    public static decimal Read(string? input)
    {
        if (input is not { Length: > 0 and <= 16 } || input[0] == '.' || input[^1] == '.' ||
            input.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            input.IndexOf('.') is var dot && dot >= 0 && input.Length - dot > 7 ||
            !decimal.TryParse(input, NumberStyles.AllowDecimalPoint, Culture, out var value) ||
            value > Maximum) throw Invalid();
        return value;
    }

    public static string Format(decimal amount) => amount.ToString("0.######", Culture);

    public static (decimal Minimum, decimal Reorder, decimal Target) Thresholds(SetLevels? input)
    {
        if (input is null || input.Revision < 0) throw Invalid();
        var min = Read(input.Minimum);
        var reorder = Read(input.Reorder);
        var target = Read(input.Target);
        if (min > reorder || reorder >= target) throw Invalid();
        return (min, reorder, target);
    }

    public static decimal Delta(PostStockEntry input)
    {
        var quantity = Read(input.Quantity);
        if (quantity == 0 || input.Sequence < 0 || input.RequestId == Guid.Empty) throw Invalid();
        return input.Kind switch { "in" => quantity, "out" => -quantity, _ => throw Invalid() };
    }

    public static StockAdvice Suggest(StockThresholds row, decimal incoming, decimal pending, bool otherUnits)
    {
        if (incoming < 0 || pending < 0) throw Invalid();
        var available = Read(row.Available);
        var projected = available + incoming + pending;
        var status = !row.Enabled ? "paused" : otherUnits ? "unit"
            : projected <= Read(row.Reorder) ? "needed"
            : available <= Read(row.Reorder) ? "covered" : "enough";
        return new(Format(projected), status == "needed" ? Format(Read(row.Target) - projected) : "0",
            status, available < Read(row.Minimum));
    }
}
