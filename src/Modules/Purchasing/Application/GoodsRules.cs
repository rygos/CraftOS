using System.Globalization;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing;

public static class GoodsRules
{
    public static decimal Amount(string? quantity) =>
        decimal.Parse(PurchaseRules.Quantity(quantity), CultureInfo.InvariantCulture);

    public static string Units(decimal amount) => amount.ToString("0.######", CultureInfo.InvariantCulture);

    public static string Verdict(string? prior, string? decision)
    {
        if (decision is not ("blocked" or "accepted" or "rejected")) throw Invalid();
        if (prior is not (null or "blocked") || prior == decision) throw Conflict();
        return decision;
    }

    public static void CheckReceipt(ReceiveGoods input, DateOnly ordered, DateOnly today)
    {
        if (input.RequestId == Guid.Empty || input.PlaceId == Guid.Empty || input.SlipLine is < 1 or > 999999 ||
            Date(input.ArrivedOn) < ordered || input.ArrivedOn > today) throw Invalid();
    }

    public static void CheckAmount(decimal remaining, decimal quantity, bool serialized)
    {
        if (quantity <= 0m || serialized && quantity != 1m) throw Invalid();
        if (quantity > remaining) throw Conflict();
    }
}
