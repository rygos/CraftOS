using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Inventory.RefillRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private async Task<StoredArticle[]> WithRefills(Guid company, ModuleActor actor, WarehouseRow target,
        StoragePlace[] places, StoredArticle[] items, CancellationToken ct)
    {
        if (target.Kind is not ("vehicle" or "site")) return items;
        var variants = items.Where(i => Shortage(i.Stock) > 0m).Select(i => i.Stock.Article.VariantId).ToArray();
        if (variants.Length == 0) return items;
        var tenant = actor.TenantId;
        if (!target.Writable || !actor.Can("inventory.stock.post"))
            return items.Select(i => Shortage(i.Stock) == 0m ? i : i with
                { Refill = new RefillAdvice(Format(Shortage(i.Stock)), "restricted", null) }).ToArray();

        var sites = await Visible(tenant, company, actor, true).Where(w => w.Kind == "main" || w.Kind == "outside")
            .ToDictionaryAsync(w => w.Code, ct);
        var codes = sites.Keys.ToArray();
        var rows = await Rows<StockAccount>(tenant, company)
            .Where(a => variants.Contains(a.VariantId) && codes.Contains(a.Warehouse)).ToArrayAsync(ct);
        var sources = (await Balances(tenant, company, rows, ct)).ToLookup(a => a.Article.VariantId);
        var tracking = Rows<TrackingRule>(tenant, company);
        var serials = await tracking.Where(t => variants.Contains(t.VariantId) && t.Serial &&
                !tracking.Any(newer => newer.VariantId == t.VariantId && newer.Revision > t.Revision))
            .Select(t => t.VariantId).ToArrayAsync(ct);
        var permitted = places.Any(p => p.Permit?.Allowed == true);

        RefillAdvice? Advice(StoredArticle item)
        {
            var stock = item.Stock;
            var missing = Shortage(stock);
            if (missing == 0m) return null;
            var gap = Format(missing);
            if (item.Hazard != null && (!item.Hazard.Approved || !permitted))
                return new RefillAdvice(gap, "safety", null);
            var variant = stock.Article.VariantId;
            var serial = serials.Contains(variant);
            var best = sources[variant].Select(balance => new
                {
                    Balance = balance, Site = sites[balance.Warehouse],
                    Amount = Transferable(balance, stock, serial)
                }).Where(source => source.Amount > 0m)
                .OrderByDescending(source => source.Amount)
                .ThenByDescending(source => source.Site.BranchId == target.Branch.Id)
                .ThenBy(source => source.Site.Code, StringComparer.Ordinal).FirstOrDefault();
            if (best == null) return new RefillAdvice(gap, "unavailable", null);
            var source = best.Balance;
            return new RefillAdvice(gap, best.Amount < missing ? "partial" : "ready",
                new RefillSource(source.Id, source.Warehouse, best.Site.Name, source.Sequence, source.Limits.Revision,
                    Format(Supply(source)), Format(best.Amount)));
        }
        return items.Select(item => item with { Refill = Advice(item) }).ToArray();
    }
}
