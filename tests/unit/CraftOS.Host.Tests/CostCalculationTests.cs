using CraftOS.Context;
using CraftOS.Sales;
using CraftOS.Sales.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class CostCalculationTests
{
    private static readonly PolicyView Policy = new(1, "EUR", "35", "54", 2500, "Test", Guid.NewGuid(), DateTime.UtcNow);
    private static readonly CostTerms Terms = new(1050, 350, 1750, 500);

    private static CostMath.Position Line(CostItem item) =>
        CostMath.Manual(item, 1, Policy, []) ?? throw new InvalidOperationException();

    private static CostMath.Position[] Reference(string quantity) =>
    [
        Line(new("material", "Set", "STK", quantity, "10", "120", null, [new("10", "100")])),
        Line(new("labor", "Montage", "H", "2", "1", null, "63", null)),
        Line(new("travel", "Anfahrt", "KM", "30", "1", "0.5", null, null)),
        Line(new("subcontract", "Prüfung", "PAU", "1", "1", "42", null, null)),
        Line(new("overhead", "Werkstatt", "PAU", "1", "1", "8", null, null))
    ];

    [Fact]
    public void ImmediatelyBelowPriceBreak()
    {
        var (lines, totals, eligible) = CostMath.Sum(Reference("9"), Policy, Terms);
        Assert.True(eligible);
        Assert.Equal(new CostSummary("108.00", "70.00", "15.00", "42.00", "8.00", "24.68", "267.68", "323.68",
            "11.33", "58.63", "393.64", "19.68", "373.96", "94.95", "25.3904"), totals);
        Assert.Null(lines[0].Threshold);
        Assert.Equal("63", lines[1].Rate);
        Assert.Equal("126.00", lines[1].Basis);
        Assert.Equal(["138.79", "161.92", "19.28", "53.97", "0.00"], lines.Select(l => l.Net));
    }

    [Fact]
    public void InclusivePriceBreakAndExactRemainder()
    {
        var (lines, totals, eligible) = CostMath.Sum(Reference("10"), Policy, Terms);
        Assert.True(eligible);
        Assert.Equal(new CostSummary("100.00", "70.00", "15.00", "42.00", "8.00", "23.84", "258.84", "314.84",
            "11.02", "57.03", "382.89", "19.14", "363.75", "93.89", "25.8117"), totals);
        Assert.Equal("10", lines[0].Threshold);
        Assert.Equal(["128.53", "161.96", "19.28", "53.98", "0.00"], lines.Select(l => l.Net));
        Assert.False(CostMath.Sum(Reference("10"), Policy with { MinimumBps = 2582 }, Terms).Eligible);
    }

    [Fact]
    public void EnforcesMinimumBeforeFormattingAndHonorsEquality()
    {
        var labor = new CostItem("labor", "Einbau", "H", "1", "1", null, "100000", null);
        var exact = Policy with { Wage = "75000" };
        var below = exact with { Wage = "75000.01" };
        var terms = new CostTerms(0, 0, 0, 0);
        var a = CostMath.Sum([CostMath.Manual(labor, 1, exact, [])!], exact, terms);
        var b = CostMath.Sum([CostMath.Manual(labor, 1, below, [])!], below, terms);
        Assert.Equal("25", a.Totals.MarginPercent);
        Assert.Equal(a.Totals.MarginPercent, b.Totals.MarginPercent);
        Assert.True(a.Eligible);
        Assert.False(b.Eligible);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1,2")]
    [InlineData("0.0000001")]
    [InlineData("1E3")]
    [InlineData(" 1")]
    [InlineData("1.")]
    [InlineData(null)]
    public void InvalidDivisorsAreNotSubstituted(string? value) =>
        Assert.Throws<ModuleException>(() => Line(new("material", "Teil", "M", "2", value, "3", null, null)));

    [Fact]
    public void RejectsUnorderedAndRepeatedThresholds()
    {
        var row = new CostItem("travel", "Fahrt", "KM", "7", "1", "0.91", null, null);
        foreach (var duplicate in new[] { "6", "6.00", "4" })
            Assert.Throws<ModuleException>(() => Line(row with { Bands = [new("6", "0.5"), new(duplicate, "0.4")] }));
        Assert.Equal(0.55m, Line(row with { Quantity = "1", Amount = "0.545" }).Cost);
    }

    [Fact]
    public void SeveralBandsApplyOnlyLastReachedAmountToTheEntireQuantity()
    {
        var result = Line(new("travel", "Fahrt", "KM", "12", "1", "0.9", null,
            [new("5", "0.81"), new("10", "0.75"), new("15", "0.7")]));
        Assert.Equal(9m, result.Cost);
        Assert.Equal(10m, result.Threshold);
    }
}
