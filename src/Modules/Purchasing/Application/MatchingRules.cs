using System.Globalization;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Purchasing.GoodsRules;

namespace CraftOS.Purchasing;

public static class MatchingRules
{
    private static decimal Value(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    private static string Unit(string value) => value switch
    {
        "STK" or "ST" => "C62",
        "M" => "MTR",
        "KG" => "KGM",
        "L" => "LTR",
        "M2" or "M²" => "MTK",
        "M3" or "M³" => "MTQ",
        _ => value
    };

    public static bool RefersTo(BilledItem bill, PurchaseLine line)
    {
        var item = line.Demand.Article;
        return new[] { item.Name, item.SupplierItem, item.Number }
            .Any(name => name.Equals(bill.Name, StringComparison.OrdinalIgnoreCase));
    }

    public static LineComparison Compare(BilledItem bill, PurchaseLine line, PurchaseDiscount? agreement,
        ReceiptPart[] available, LineComparison[] earlier)
    {
        var demand = line.Demand;
        var invoiced = earlier.Sum(item => Value(item.Bill.Quantity));
        var quantity = Value(bill.Quantity);
        var remaining = Value(demand.Quantity) - invoiced;
        var total = available.Sum(lot => Value(lot.Quantity));
        var account = demand.Project == null ? null : new CostAccount(demand.Project, demand.Plan);
        var result = new LineComparison(bill, null, line.Position, demand.Article.Name, demand.Unit, demand.Quantity,
            Units(total), Units(invoiced), Account: account);
        if (Unit(demand.Unit) != bill.Unit) return result with { Problem = "unit" };
        if (quantity > remaining) return result with { Problem = "quantity" };

        // Shop offers already include their discount and can quote a price for several units.
        var (price, basis) = demand.ShopSource is { } shop
            ? (Value(shop.NetPrice), Value(shop.PriceBasis))
            : (Value(demand.UnitNet) * (100m - Value(agreement?.Discount ?? "0")), 100m);
        var expected = decimal.Round(quantity * price / basis, 2, MidpointRounding.AwayFromZero);
        result = result with { ExpectedNet = expected.ToString("F2", CultureInfo.InvariantCulture) };
        var rest = Value(line.Net) - earlier.Sum(item => Value(item.Bill.Net));
        if (price / basis != Value(bill.Price) / Value(bill.Basis) || expected != Value(bill.Net) ||
            expected > rest || quantity == remaining && expected != rest)
            result = result with { Problem = "price" };
        if (quantity > total) return result with { Problem = result.Problem ?? "receipt" };

        var used = new List<ReceiptPart>();
        foreach (var lot in available)
        {
            var take = Math.Min(quantity, Value(lot.Quantity));
            if (take > 0) used.Add(lot with { Quantity = Units(take) });
            quantity -= take;
            if (quantity == 0) break;
        }
        return result with { Deliveries = used.ToArray() };
    }
}
