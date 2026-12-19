using System.Globalization;
using CraftOS.Catalog.Contracts.V1;
using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Purchasing;

public sealed record PriceQuestion(Guid RequestId, string Article, string Variant, string Quantity, string Unit, string Currency);
public sealed record PriceReply(PriceQuestion Request, DateTimeOffset AsOf, string Pack, int PriceQuantity,
    string NetPrice, string Available);

public static class InquiryRules
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private static decimal Value(string value, int scale, decimal limit)
    {
        if (value is not { Length: > 0 and <= 20 } || !char.IsAsciiDigit(value[0]) || !char.IsAsciiDigit(value[^1]) ||
            value.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            value.IndexOf('.') is var dot && dot >= 0 && value.Length - dot - 1 > scale ||
            !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, Culture, out var result) || result >= limit)
            throw Invalid();
        return result;
    }

    private static string DecimalText(decimal value) => value.ToString("0.##############", Culture);

    public static string DemandQuantity(DemandLine line, PackView[] packs)
    {
        var pack = packs.SingleOrDefault(p => p.Code == line.Unit) ?? throw Invalid();
        var count = decimal.Parse(PurchaseRules.Quantity(line.Quantity), Culture);
        return PurchaseRules.Quantity((count * Value(pack.Factor, 6, 1_000_000m)).ToString("0.############", Culture));
    }

    public static SupplierAnswer Evaluate(InquirySupplier supplier, PriceQuestion question, PriceReply? reply,
        PackView[] packs, DateTimeOffset now)
    {
        SupplierAnswer Reject(string reason) => new(question.RequestId, supplier, reason, null);
        if (reply == null || reply.Request != question || reply.AsOf > now) return Reject("invalid");
        if (reply.AsOf <= now - Lifetime) return Reject("expired");
        var pack = packs.SingleOrDefault(p => p.Code == reply.Pack);
        if (pack == null || reply.PriceQuantity is < 1 or > 1_000_000) return Reject("invalid");
        try
        {
            var basis = Value(pack.Factor, 6, 1_000_000m) * reply.PriceQuantity;
            var price = Value(reply.NetPrice, 4, 100_000_000m);
            var stock = Value(reply.Available, 6, 1_000_000_000m);
            var count = decimal.Parse(PurchaseRules.Quantity(question.Quantity), Culture);
            if (basis is <= 0 or > 1_000_000m || price == 0) return Reject("invalid");
            var total = decimal.Round(count * price / basis, 2, MidpointRounding.AwayFromZero);
            var offer = new InquiryOffer(reply.AsOf, reply.AsOf + Lifetime, pack.Code, reply.PriceQuantity,
                DecimalText(basis), price.ToString("0.00##", Culture),
                DecimalText(decimal.Round(price / basis, 14, MidpointRounding.ToEven)),
                PurchaseRules.Money(total.ToString("0.00", Culture)), DecimalText(stock), stock >= count);
            return new(question.RequestId, supplier, null, offer);
        }
        catch (ModuleException error) when (error.Failure == Failure.Invalid) { return Reject("invalid"); }
    }
}
