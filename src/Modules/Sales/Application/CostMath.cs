using System.Globalization;
using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Sales;

public static class CostMath
{
    internal const string Rule = "net-cost-v1";
    internal static readonly CultureInfo Numeric = CultureInfo.InvariantCulture;
    internal static string Text(decimal amount) => amount.ToString("0.############", Numeric);
    internal static string Money(decimal amount) => amount.ToString("0.00", Numeric);
    internal static decimal Round(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static string Label(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl)) throw Invalid();
        return value.Trim();
    }

    public static decimal Positive(string? text, int scale = 4, decimal limit = 100000000m)
    {
        if (text is null || text.Length is 0 or > 24 || !char.IsAsciiDigit(text[0]) || !char.IsAsciiDigit(text[^1]) ||
            text.Any(c => !char.IsAsciiDigit(c) && c != '.') ||
            (text.IndexOf('.') is var dot && dot >= 0 && text.Length - dot - 1 > scale) ||
            !decimal.TryParse(text, NumberStyles.AllowDecimalPoint, Numeric, out var value) ||
            value <= 0m || value >= limit) throw Invalid();
        return value;
    }

    internal static void Validate(RunCalculation input)
    {
        if (input.RequestId == Guid.Empty || input.PolicyRevision < 1 || input.PriceDate.Year is < 1900 or > 9998 ||
            input.Items is { Length: > 100 } || (input.Items is not { Length: > 0 } && input.Standard is null) ||
            input.Terms is not { OverheadBps: >= 0 and <= 100000, ProfitBps: >= 0 and <= 100000,
                RiskBps: >= 0 and <= 100000, DiscountBps: >= 0 and < 10000 }) throw Invalid();
        Label(input.Title, 160);
    }

    internal sealed record Position(string Kind, string Name, string Unit, decimal Quantity, decimal PriceUnit,
        decimal Amount, decimal? Threshold, decimal? Rate, decimal Cost, decimal Basis, SourcePrice? Source);

    internal static Position Labor(PolicyView policy, string name, decimal hours, string? custom)
    {
        var rate = Positive(custom ?? policy.Rate);
        var wage = Positive(policy.Wage);
        return new("labor", name, "H", hours, 1, wage, null, rate, Round(wage * hours), Round(rate * hours), null);
    }

    internal static Position? Manual(CostItem row, int index, PolicyView policy, List<CostIssue> issues)
    {
        if (row is null || row.Kind is not ("material" or "labor" or "travel" or "subcontract" or "overhead") ||
            row.Bands is { Length: > 16 }) throw Invalid();
        var name = Label(row.Name, 160);
        var unit = Label(row.Unit, 16);
        var divisor = Positive(row.PriceUnit, 6);
        if (row.Kind == "labor" && (unit != "H" || divisor != 1 || row.Amount is not null || row.Bands is { Length: > 0 }))
            throw Invalid();
        if (row.Kind != "labor" && row.Rate is not null) throw Invalid();
        if (string.IsNullOrWhiteSpace(row.Quantity))
        {
            issues.Add(new(index, "quantity", name));
            return null;
        }
        var quantity = Positive(row.Quantity, 6);
        if (row.Kind == "labor") return Labor(policy, name, quantity, row.Rate);
        if (string.IsNullOrWhiteSpace(row.Amount))
        {
            issues.Add(new(index, "price", name));
            return null;
        }
        var amount = Positive(row.Amount);
        decimal last = 0;
        decimal? threshold = null;
        foreach (var band in row.Bands ?? [])
        {
            if (band is null) throw Invalid();
            var from = Positive(band.From, 6);
            var price = Positive(band.Amount);
            if (from <= last) throw Invalid();
            last = from;
            if (quantity < from) continue;
            amount = price;
            threshold = from;
        }
        var cost = Round(quantity * amount / divisor);
        return new(row.Kind, name, unit, quantity, divisor, amount, threshold, null, cost, cost, null);
    }

    internal static (CalculatedItem[] Items, CostSummary Totals, bool Eligible) Sum(
        IReadOnlyList<Position> positions, PolicyView policy, CostTerms terms)
    {
        if (positions.Count is 0 or > 100 || positions.Any(p => p.Cost <= 0m || p.Basis <= 0m)) throw Invalid();
        decimal Total(string kind) => positions.Where(p => p.Kind == kind).Sum(p => p.Cost);
        static decimal Percent(decimal value, int bps) => Round(value * bps / 10000m);
        var overheadFixed = Total("overhead");
        var direct = positions.Sum(p => p.Cost) - overheadFixed;
        var weight = positions.Sum(p => p.Basis) - overheadFixed;
        if (direct <= 0 || weight <= 0 || direct + weight + overheadFixed > 1000000000000m) throw Invalid();
        var overhead = Percent(direct, terms.OverheadBps);
        var costs = direct + overheadFixed + overhead;
        var basis = weight + overheadFixed + overhead;
        var risk = Percent(basis, terms.RiskBps);
        var profit = Percent(basis + risk, terms.ProfitBps);
        var before = basis + risk + profit;
        var discount = Percent(before, terms.DiscountBps);
        var net = before - discount;
        if (net <= 0) throw Invalid();
        var surplus = net - costs - risk;
        var eligible = surplus * 10000m >= net * policy.MinimumBps;
        var margin = decimal.Round(100m * surplus / net, 4, MidpointRounding.AwayFromZero);
        var totals = new CostSummary(Money(Total("material")), Money(Total("labor")), Money(Total("travel")),
            Money(Total("subcontract")), Money(overheadFixed), Money(overhead), Money(costs), Money(basis),
            Money(risk), Money(profit), Money(before), Money(discount), Money(net), Money(surplus), Text(margin));

        // Cumulative targets allocate every cent exactly once, including the final rounding remainder.
        var items = new List<CalculatedItem>();
        decimal cumulative = 0, distributed = 0;
        foreach (var line in positions)
        {
            if (line.Kind != "overhead") cumulative += line.Basis;
            var target = Round(net * cumulative / weight);
            items.Add(new(line.Kind, line.Name, line.Unit, Text(line.Quantity), Text(line.PriceUnit), Text(line.Amount),
                line.Threshold is decimal from ? Text(from) : null, line.Rate is decimal rate ? Text(rate) : null,
                Money(line.Cost), Money(line.Basis), Money(target - distributed), line.Source));
            distributed = target;
        }
        return (items.ToArray(), totals, eligible);
    }
}
