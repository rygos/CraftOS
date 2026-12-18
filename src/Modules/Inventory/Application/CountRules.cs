using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory;

public static class CountRules
{
    public static decimal Counted(string? amount, string? serial)
    {
        var value = Read(amount);
        if (serial != null && value is not (0m or 1m)) throw Invalid();
        return value;
    }

    public static string? Identifier(bool required, string? scanned, string? entered)
    {
        var value = Label(entered);
        if (!required && value != null || required && scanned == null && value == null) throw Invalid();
        if (scanned != null && value != null && value != scanned) throw Conflict();
        return scanned ?? value;
    }

    public static void CheckReview(string? decision, bool participated, bool stale)
    {
        if (decision is not ("approve" or "reject")) throw Invalid();
        if (participated) throw Forbidden();
        if (stale && decision == "approve") throw Conflict();
    }
}
