using System.Globalization;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing;

public static class CartRules
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    public static CartQuote Normalize(CartQuote input)
    {
        if (input.RequestId == Guid.Empty || input.Position is < 1 or > 100 || input.SupplierItem.Length > 15 ||
            input.Unit.Length > 4 || Number(input.Unit) == "EUR") throw Invalid();
        var basis = Value(input.PriceBasis, 2);
        var quantity = PurchaseRules.Quantity(input.Quantity);
        if (quantity.Contains('.') && quantity.Split('.')[1].Length > 2) throw Invalid();
        return input with
        {
            SupplierItem = Number(input.SupplierItem), Quantity = quantity, Unit = Number(input.Unit),
            PriceBasis = basis.ToString("0.##", Culture),
            NetPrice = input.NetPrice == null ? null : Value(input.NetPrice, 4).ToString("0.00##", Culture),
            Title = input.Title == null ? null : Text(input.Title, 100),
            Notice = input.Notice == null ? null : Text(input.Notice, 256)
        };
    }

    private static decimal Value(string value, int places)
    {
        if (value.Length is 0 or > 15 || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[^1]) ||
            value.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            value.IndexOf('.') is var dot && dot >= 0 && value.Length - dot - 1 > places ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var number) || number <= 0 ||
            number.ToString("0.####", Culture).Count(char.IsAsciiDigit) > 10) throw Invalid();
        return number;
    }

    public static string UnitNet(string price, string basis) =>
        decimal.Round(Value(price, 4) / Value(basis, 2), 14, MidpointRounding.ToEven).ToString("0.00############", Culture);

    public static string Net(string quantity, string price, string basis)
    {
        var count = decimal.Parse(PurchaseRules.Quantity(quantity), Culture);
        var amount = decimal.Round(count * Value(price, 4) / Value(basis, 2), 2, MidpointRounding.AwayFromZero);
        return PurchaseRules.Money(amount.ToString("0.00", Culture));
    }

    public static void CheckAmounts(CartQuote[] items)
    {
        var priced = items.Where(row => row.NetPrice != null).ToArray();
        if (priced.Length == 0) return;
        var total = priced.Sum(row => decimal.Parse(Net(row.Quantity, row.NetPrice!, row.PriceBasis), Culture));
        PurchaseRules.Money(total.ToString("0.00", Culture));
    }

    public static string? Total(CartMatch[] rows) => rows.All(r => r.Problem == null && r.Net != null)
        ? PurchaseRules.Money(rows.Sum(r => decimal.Parse(r.Net!, Culture)).ToString("0.00", Culture)) : null;
}
