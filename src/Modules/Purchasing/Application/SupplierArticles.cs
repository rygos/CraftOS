using CraftOS.Catalog.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;

namespace CraftOS.Purchasing;

public sealed class SupplierArticles(IProductCatalog catalog)
{
    public async Task<SupplyItem> Find(Guid tenant, string supplier, string number, CancellationToken ct)
    {
        var key = SupplierRules.Number(number);
        var item = await catalog.Find(tenant, new LookupNumber("supplier", supplier, key), ct);
        return new SupplyItem(item.Product.Id, item.Product.Number, item.Product.Name, key,
            item.Variants.Where(v => !v.Retired).Select(v => new SupplyVariant(v.Id, v.Code, v.Name)).ToArray());
    }
}
