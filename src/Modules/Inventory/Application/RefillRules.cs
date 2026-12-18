using CraftOS.Inventory.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory;

public static class RefillRules
{
    public static decimal Shortage(StockBalance target) =>
        target.Limits.Enabled ? Math.Max(0m, Read(target.Limits.Target) - Read(target.Available)) : 0m;

    public static decimal Supply(StockBalance source) =>
        Math.Max(0m, Read(source.Available) - (source.Limits.Enabled ? Read(source.Limits.Minimum) : 0m));

    public static decimal Transferable(StockBalance source, StockBalance target, bool serial)
    {
        if (source.Unit != target.Unit || source.Article.ProductId != target.Article.ProductId ||
            source.Article.VariantId != target.Article.VariantId) return 0m;
        var quantity = Math.Min(Shortage(target), Math.Min(Supply(source), Maximum - Read(target.OnHand)));
        return serial ? decimal.Truncate(quantity) : quantity;
    }

    public static void Check(StockBalance source, string from, StockBalance target, string to,
        RefillRevisions revisions, decimal quantity, bool serial)
    {
        if (from is not ("main" or "outside") || to is not ("vehicle" or "site")) throw Invalid();
        if (revisions.Source != source.Limits.Revision || revisions.Target != target.Limits.Revision ||
            quantity > Transferable(source, target, serial)) throw Conflict();
    }
}
