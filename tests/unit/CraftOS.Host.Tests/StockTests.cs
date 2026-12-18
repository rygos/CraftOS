using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Xunit;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Host.Tests;

public sealed class StockTests
{
    [Theory]
    [InlineData("10.000001", "0", "0", "enough", "0", false)]
    [InlineData("10", "0", "0", "needed", "14", false)]
    [InlineData("4", "0", "2.5", "needed", "17.5", false)]
    [InlineData("3.000001", "2.1", "3", "needed", "15.899999", true)]
    [InlineData("3", "6", "2", "covered", "0", true)]
    [InlineData("0", "24", "0", "covered", "0", true)]
    public void ReplenishmentDistinguishesRealStockFromCoverage(string available, string incoming, string pending,
        string status, string quantity, bool low)
    {
        var advice = Suggest(new(available, "4", "10", "24", true), Read(incoming), Read(pending), false);
        Assert.Equal(status, advice.Status);
        Assert.Equal(quantity, advice.Suggested);
        Assert.Equal(low, advice.BelowMinimum);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1,2")]
    [InlineData("1.2345678")]
    [InlineData("1e4")]
    [InlineData("1000000000")]
    [InlineData("0.")]
    public void RejectsUnrepresentableAmounts(string amount) =>
        Assert.Throws<ModuleException>(() => Read(amount));

    [Fact]
    public void AUnitMismatchOrPauseHoldsBackTheProposal()
    {
        var row = new StockThresholds("1", "2", "2", "8", true);
        Assert.Equal(new StockAdvice("1", "0", "unit", true), Suggest(row, 0, 0, true));
        Assert.Equal(new StockAdvice("1", "0", "paused", true), Suggest(row with { Enabled = false }, 0, 0, false));
    }

    [Fact]
    public void MinimumMayEqualTriggerButTargetMustBeHigher()
    {
        var levels = new SetLevels(0, "4", "4", "8", true, "Freigabe");
        Assert.Equal((4m, 4m, 8m), Thresholds(levels));
        Assert.Throws<ModuleException>(() => Thresholds(levels with { Minimum = "4.000001" }));
        Assert.Throws<ModuleException>(() => Thresholds(levels with { Target = "4" }));
    }
}
