using CraftOS.Context;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class GoodsTests
{
    [Theory]
    [InlineData("blocked", "accepted")]
    [InlineData("blocked", "rejected")]
    [InlineData(null, "blocked")]
    [InlineData(null, "accepted")]
    public void AllowsOneFinalDecision(string? previous, string decision) =>
        Assert.Equal(decision, GoodsRules.Verdict(previous, decision));

    [Theory]
    [InlineData("blocked", "blocked")]
    [InlineData("accepted", "blocked")]
    [InlineData("rejected", "accepted")]
    [InlineData(null, "posted")]
    public void PreventsReplacingFinalDecisions(string? previous, string decision) =>
        Assert.Throws<ModuleException>(() => GoodsRules.Verdict(previous, decision));

    [Fact]
    public void PartsAndSerialsRespectTheirOwnLimits()
    {
        GoodsRules.CheckAmount(1.25m, 1.25m, false);
        GoodsRules.CheckAmount(2m, 1m, true);
        Assert.Throws<ModuleException>(() => GoodsRules.CheckAmount(1.25m, 1.250001m, false));
        Assert.Throws<ModuleException>(() => GoodsRules.CheckAmount(2m, 0.5m, true));
        Assert.Throws<ModuleException>(() => GoodsRules.CheckAmount(2m, 2m, true));
        Assert.Equal("1.234567", GoodsRules.Units(GoodsRules.Amount("1.234567")));
    }

    [Fact]
    public void DocumentsArrivalBetweenOrderDateAndBusinessDay()
    {
        var ordered = new DateOnly(2026, 12, 10);
        var today = ordered.AddDays(2);
        var input = new ReceiveGoods(Guid.NewGuid(), Guid.NewGuid(), "LS-1", 1, today, "2", null);
        GoodsRules.CheckReceipt(input, ordered, today);
        GoodsRules.CheckReceipt(input with { ArrivedOn = ordered }, ordered, today);
        foreach (var date in new[] { ordered.AddDays(-1), today.AddDays(1) })
            Assert.Throws<ModuleException>(() => GoodsRules.CheckReceipt(input with { ArrivedOn = date }, ordered, today));
    }
}
