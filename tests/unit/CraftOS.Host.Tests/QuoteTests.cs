using CraftOS.Context;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class QuoteTests
{
    private static QuoteItem Line(string name, string kind, bool included, decimal price, string? group = null,
        string? package = null, decimal quantity = 1m) =>
        QuoteRules.Line(new(kind, group, included, name, name, "1", "STK", "1", null, null, package, package),
            name, "STK", quantity, price, null);

    private static QuoteVariant Basic() => QuoteRules.Variant("Kompakt", "Compact",
    [
        Line("Basis", "fixed", true, 500m),
        Line("Standard", "alternative", true, 25.555m, "A", "Bau"),
        Line("Plus", "alternative", false, 40m, "A", "Bau"),
        Line("Service", "optional", true, 5m, package: "Bau", quantity: 1.5m),
        Line("Aufwand", "demand", false, 10m, package: "Fahrt")
    ]);

    private static QuoteView Quote(QuoteVariant variant)
    {
        var layout = new QuoteLayout(Guid.NewGuid(), 1, "W", "teal", null, "Firma", "Ort", "Kunde", "Test", "Text");
        return new(Guid.NewGuid(), 1, Guid.NewGuid(), new(Guid.NewGuid(), 1, "K-1", "Kunde", []),
            new(2026, 12, 12), new(2026, 12, 18), "EUR", layout, layout, [variant], Guid.NewGuid(), DateTime.UtcNow);
    }

    [Fact]
    public void StablePackageSubtotalsIncludeOnlyChosenLines()
    {
        var variant = Basic();
        Assert.Equal("533.06", variant.Net);
        Assert.Equal("33.06", variant.Packages[0].Net);
        Assert.Equal("0.00", variant.Packages[1].Net);
        var original = Quote(variant);
        var changed = new SelectQuote(original.CompanyId, 1, variant.Id,
            [variant.Items[0].Id, variant.Items[2].Id, variant.Items[4].Id], "en");
        var repriced = QuoteRules.Select(original, changed, false);
        Assert.Equal("550.00", repriced.Net);
        Assert.Equal("40.00", repriced.Packages[0].Net);
        Assert.Equal("10.00", repriced.Packages[1].Net);
        Assert.Equal("533.06", original.Variants.Single().Net);
        Assert.Throws<ModuleException>(() => QuoteRules.Select(original, changed, true));
    }

    [Fact]
    public void AlternativeNamesCannotSplitOneGroupByCase()
    {
        var items = new[] { Line("A", "alternative", true, 5m, "A"), Line("B", "alternative", true, 7m, "a") };
        Assert.Throws<ModuleException>(() => QuoteRules.Variant("K", null, items));
        Assert.Throws<ModuleException>(() => QuoteRules.Variant("K", null, [items[0]]));
        Assert.Throws<ModuleException>(() => QuoteRules.Variant("K", null, [Line("Pflicht", "fixed", false, 50m)]));
        Assert.Throws<ModuleException>(() => QuoteRules.Variant("K", null, [Line("Wahl", "optional", false, 50m)]));
    }

    [Theory]
    [InlineData("unknown", null)]
    [InlineData("alternative", " ")]
    [InlineData("alternative", "A/B")]
    [InlineData("optional", "A")]
    public void RejectsUnknownOrAmbiguousGroups(string kind, string? group) =>
        Assert.Throws<ModuleException>(() => Line("Montage", kind, true, 100m, group));

    [Theory]
    [InlineData("fr")]
    [InlineData("DE")]
    [InlineData("")]
    public void NoLanguageFallback(string language)
    {
        var variant = Basic();
        var original = Quote(variant);
        var selection = new SelectQuote(original.CompanyId, 1, variant.Id, null, language);
        Assert.Throws<ModuleException>(() => QuoteRules.Select(original, selection, true));
    }

    [Fact]
    public void MandatoryTranslationAppliesEvenToUnselectedRows()
    {
        var variant = Basic();
        variant.Items[4] = variant.Items[4] with { EnglishName = null };
        var original = Quote(variant);
        var choice = new SelectQuote(original.CompanyId, 1, variant.Id, null, "de");
        Assert.Equal("533.06", QuoteRules.Select(original, choice, true).Net);
        Assert.Throws<ModuleException>(() => QuoteRules.Select(original, choice with { Language = "en" }, true));
        Assert.Throws<ModuleException>(() => QuoteRules.Select(original, choice with { Revision = 2 }, true));
        Assert.Throws<ModuleException>(() => QuoteRules.Select(original, choice with { CompanyId = Guid.NewGuid() }, true));
    }

    [Fact]
    public void AllCentBoundariesUseTheFullExtendedValue()
    {
        Assert.Equal("5.01", Line("A", "fixed", true, 1.001m, quantity: 5).Net);
        Assert.Throws<ModuleException>(() => Line("B", "fixed", true, 0.001m));
        Assert.Throws<ModuleException>(() => Line("C", "fixed", true, 99999999m, quantity: 99999999m));
    }
}
