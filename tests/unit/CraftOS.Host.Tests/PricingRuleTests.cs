using CraftOS.Catalog;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class PricingRuleTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1,1")]
    [InlineData(".25")]
    [InlineData("1e4")]
    [InlineData("99999.0000001")]
    [InlineData("1000000")]
    [InlineData("1.0 ")]
    [InlineData(null)]
    public void FactorMustBeAPositiveExactDecimal(string? input) =>
        Assert.Throws<ModuleException>(() => PricingRules.Factor(input));

    [Theory]
    [InlineData("99.99999")]
    [InlineData("0")]
    [InlineData("100000000")]
    [InlineData("1.2.3")]
    [InlineData("-10")]
    public void InvalidAmountIsNeverRoundedOnInput(string input) =>
        Assert.Throws<ModuleException>(() => PricingRules.Amount(input));

    [Theory]
    [InlineData("100")]
    [InlineData("-0.01")]
    [InlineData("0.001")]
    public void DiscountNeedsAPositiveRemainder(string input) =>
        Assert.Throws<ModuleException>(() => PricingRules.Discount(input));

    [Fact]
    public void ExactComparisonUsesBoundsAndNeverRoundsBeforeOrdering()
    {
        Assert.Equal(0, PricingRules.Compare(10m, 3m, 100m, 30m));
        Assert.True(PricingRules.Compare(10m, 3m, 99.9999m, 30m) > 0);
        var high = PricingRules.Net(PricingRules.Amount("99999999.9999"), PricingRules.Discount("0.01"));
        var many = PricingRules.BaseQuantity(PricingRules.Factor("999999.999999"), 1);
        Assert.True(PricingRules.Compare(high, many, high, 1_000_000m) > 0);
        Assert.Equal(2.5m, PricingRules.BaseQuantity(0.125m, 20));
        Assert.Throws<ModuleException>(() => PricingRules.BaseQuantity(10m, 100001));
        Assert.Throws<ModuleException>(() => PricingRules.BaseQuantity(1m, 0));
    }

    [Fact]
    public void SmallestNetPriceIsVisibleAndCarriesItsRule()
    {
        var tenant = Guid.NewGuid();
        var variant = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var basis = new PriceBasis(tenant, variant, "M", "EUR", actor, now);
        var unit = new PackUnit(tenant, variant, "M", 1m, actor, now);
        var price = new PriceEdition(tenant, Guid.NewGuid(), variant, "sale", "", 1,
            new DateOnly(2026, 12, 1), "M", 1000000, 0.0001m, 99.99m, PricingRules.Rule, "Test", null, actor, now);
        var result = PricingRules.View(price, basis, unit);
        Assert.Equal("0.00000000000001", result.UnitNet);
        Assert.Equal(PricingRules.Rule, result.Rule);
        Assert.Equal("0.00000001", result.NetAmount);
        Assert.Equal("0.33333333333333", PricingRules.View(price with
            { Amount = 1m, Quantity = 3, Discount = 0m }, basis, unit).UnitNet);
        Assert.Throws<ModuleException>(() => PricingRules.View(price with { Rule = "future" }, basis, unit));
    }
}
