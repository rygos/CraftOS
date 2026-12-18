using System.Globalization;
using CraftOS.Inventory.Contracts.V1;
using CraftOS.Purchasing.Contracts.V1;

namespace CraftOS.Purchasing;

public sealed record StockCover(Guid Variant, string Warehouse, string Unit, decimal Incoming, decimal Pending);

public sealed class SupplyPlanner(IStockBook inventory)
{
    public async Task<PurchasePage<ReorderPoint>> List(Guid tenant, Guid company, string? warehouse, Guid? after,
        CancellationToken ct)
    {
        var page = await inventory.List(tenant, company, warehouse, after, ct);
        return new(page.Items.Select(Point).ToArray(), page.Next);
    }

    public async Task<ReorderPoint> Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Point(await inventory.Balance(tenant, company, id, ct));

    private static ReorderPoint Point(StockBalance balance)
    {
        var article = balance.Article;
        var limits = balance.Limits;
        return new(balance.Id, balance.Warehouse, article.ProductId, article.VariantId, article.Number, article.Name,
            article.Variant, balance.Unit, limits.Revision, balance.Sequence, limits.Enabled, limits.Minimum,
            limits.Reorder, limits.Target, balance.OnHand, balance.Reserved, balance.Available);
    }

    public RestockProposal Advise(ReorderPoint point, StockCover[] coverage)
    {
        var matches = coverage.Where(row => row.Warehouse == point.Warehouse && row.Variant == point.VariantId).ToArray();
        var same = matches.Where(row => row.Unit == point.Unit).ToArray();
        var incoming = same.Sum(row => row.Incoming);
        var pending = same.Sum(row => row.Pending);
        var advice = inventory.Advise(new StockThresholds(point.Available, point.Minimum, point.Reorder, point.Target,
            point.Enabled), incoming, pending, matches.Length != same.Length);
        return new(point, incoming.ToString("0.######", CultureInfo.InvariantCulture),
            pending.ToString("0.######", CultureInfo.InvariantCulture), advice.Projected,
            advice.Suggested, advice.Status, advice.BelowMinimum);
    }
}
