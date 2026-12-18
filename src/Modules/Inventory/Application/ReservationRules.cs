using CraftOS.Inventory.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory;

public static class ReservationRules
{
    public static (decimal Held, decimal Picked) Change(HeldStock current, string action, decimal quantity)
    {
        if (quantity <= 0m || current.Serial != null && quantity != 1m) throw Invalid();
        var remaining = Read(current.Quantity);
        var picked = Read(current.Picked);
        var unpicked = remaining - picked;
        return action switch
        {
            "pick" when quantity <= unpicked => (0m, quantity),
            "put-back" when quantity <= picked => (0m, -quantity),
            "issue" when quantity <= picked => (-quantity, -quantity),
            "release" when quantity <= unpicked => (-quantity, 0m),
            "pick" or "put-back" or "issue" or "release" => throw Conflict(),
            _ => throw Invalid()
        };
    }
}
