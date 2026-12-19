using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;

namespace CraftOS.Purchasing;

public sealed class SupplierArticles(IProductCatalog catalog, ICatalogPricing prices)
{
    public async Task<SupplyItem> Find(Guid tenant, string supplier, string number, CancellationToken ct)
    {
        var key = SupplierRules.Number(number);
        var item = await catalog.Find(tenant, new LookupNumber("supplier", supplier, key), ct);
        return new SupplyItem(item.Product.Id, item.Product.Number, item.Product.Name, key,
            item.Variants.Where(v => !v.Retired).Select(v => new SupplyVariant(v.Id, v.Code, v.Name)).ToArray());
    }

    public async Task<CartMatch> Match(Guid tenant, string supplier, CartQuote item, CancellationToken ct)
    {
        var row = CartRules.Normalize(item);
        var price = row.NetPrice;
        var unitNet = price == null ? null : CartRules.UnitNet(price, row.PriceBasis);
        var net = price == null ? null : CartRules.Net(row.Quantity, price, row.PriceBasis);
        CartMatch Result(string? problem, DemandItem? article = null) => new(row, article, unitNet, net, problem);
        SupplyItem product;
        try { product = await Find(tenant, supplier, row.SupplierItem, ct); }
        catch (ModuleException error) when (error.Failure == Failure.NotFound) { return Result("article"); }
        var variant = row.Variant != null ? product.Variants.SingleOrDefault(v => v.Code == row.Variant)
            : product.Variants.Length == 1 ? product.Variants[0]
            : product.Variants.SingleOrDefault(v => v.Code == "STD");
        if (variant == null) return Result("variant");
        var selected = PurchaseRules.Article(product, variant.Id);
        var basis = await prices.Setup(tenant, variant.Id, ct);
        if (basis.Unit != null && (basis.Unit != row.Unit || basis.Currency != "EUR")) return Result("basis", selected);
        return Result(price == null ? "price" : null, selected);
    }
}
