using CraftOS.Sales.Contracts.V1;
using static CraftOS.Context.ModuleException;
using static CraftOS.Sales.CostMath;

namespace CraftOS.Sales;

public static class QuoteRules
{
    internal static string? Optional(string? value, int limit) =>
        string.IsNullOrWhiteSpace(value) ? null : Label(value, limit);

    internal static void Validate(NewQuote input)
    {
        if (input.RequestId == Guid.Empty || input.CompanyId == Guid.Empty || input.CustomerId == Guid.Empty ||
            input.CustomerRevision < 1 || input.Issued.Year < 1900 || input.ValidUntil < input.Issued ||
            input.Currency is not ("EUR" or "CHF" or "GBP" or "USD") || input.German is null ||
            input.Variants is not { Length: >= 1 and <= 8 } || input.English?.FormId == input.German.FormId)
            throw Invalid();
        var count = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var variant in input.Variants)
        {
            if (variant is null || variant.Items is not { Length: >= 1 and <= 60 } ||
                !names.Add(Label(variant.Name, 90))) throw Invalid();
            count += variant.Items.Length;
            if (count > 120 || variant.Items.Any(line => line is null)) throw Invalid();
        }
    }

    internal static string LineNet(decimal quantity, decimal price)
    {
        var total = Round(quantity * price);
        if (total <= 0m || total > 1000000000000m) throw Invalid();
        return Money(total);
    }

    internal static QuoteItem Line(QuoteItemInput input, string name, string unit, decimal quantity, decimal price,
        AssemblyReference? assembly)
    {
        var group = Optional(input.Group, 24);
        if (input.Kind is not ("fixed" or "alternative" or "optional" or "demand") ||
            (input.Kind == "alternative") != (group is not null) ||
            group != null && group.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))) throw Invalid();
        var total = LineNet(quantity, price);
        var package = Optional(input.Package, 70);
        var translation = Optional(input.EnglishPackage, 70);
        if (package is null && translation != null) throw Invalid();
        return new(Guid.CreateVersion7(), input.Kind, group, input.Selected, Label(name, 160),
            Optional(input.EnglishName, 160), Text(quantity), Label(unit, 16), Text(price), total, assembly,
            input.EstimateId, package, translation);
    }

    internal static QuoteVariant Variant(string? name, string? english, QuoteItem[] items)
    {
        if (items.Length == 0 || items.Any(item => item.Kind == "fixed" && !item.Selected) ||
            items.All(item => !item.Selected)) throw Invalid();
        foreach (var group in items.Where(i => i.Kind == "alternative").GroupBy(i => i.Group, StringComparer.OrdinalIgnoreCase))
            if (group.Count() < 2 || group.Count(i => i.Selected) != 1) throw Invalid();
        decimal Amount(QuoteItem item) => item.Selected ? decimal.Parse(item.Net, Numeric) : 0m;
        var packages = items.Where(i => i.Package is not null).GroupBy(i => i.Package!, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                if (g.Select(i => i.EnglishPackage).Distinct().Count() != 1 || g.Select(i => i.Package).Distinct().Count() != 1)
                    throw Invalid();
                return new EquipmentTotal(g.Key, g.First().EnglishPackage, Money(g.Sum(Amount)));
            }).ToArray();
        return new(Guid.CreateVersion7(), Label(name, 90), Optional(english, 90), items, packages, Money(items.Sum(Amount)));
    }

    public static QuotePrint Select(QuoteView quote, SelectQuote input, bool fixedSelection)
    {
        if (quote.CompanyId != input.CompanyId) throw Missing();
        if (quote.Revision != input.Revision) throw Conflict();
        var variant = quote.Variants.SingleOrDefault(v => v.Id == input.VariantId) ?? throw Missing();
        if (input.Language is not ("de" or "en")) throw Invalid();
        var en = input.Language == "en";
        var layout = en ? quote.English ?? throw Conflict() : quote.German;
        string Local(string original, string? translation) => en ? translation ?? throw Conflict() : original;
        if (input.Selected != null)
        {
            var selected = input.Selected.ToHashSet();
            if (fixedSelection || selected.Count != input.Selected.Length || selected.Except(variant.Items.Select(i => i.Id)).Any())
                throw Invalid();
            var items = variant.Items.Select(i => i with { Selected = selected.Contains(i.Id) }).ToArray();
            variant = Variant(variant.Name, variant.EnglishName, items) with { Id = variant.Id };
        }
        var rows = variant.Items.Select(item => new QuotePrintLine(item.Id, Local(item.Name, item.EnglishName),
            item.Kind, item.Group, item.Selected, item.Quantity, item.Unit, item.UnitNet, item.Net,
            item.Package is null ? null : Local(item.Package, item.EnglishPackage))).ToArray();
        var packages = variant.Packages.Select(p => new PackagePrice(Local(p.Name, p.EnglishName), p.Net)).ToArray();
        return new(quote.Id, quote.Revision, variant.Id, Local(variant.Name, variant.EnglishName),
            input.Language, quote.Currency, quote.Issued, quote.ValidUntil, layout, rows, packages, variant.Net);
    }
}
