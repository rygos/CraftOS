using System.Text.Json;
using CraftOS.Context;
using CraftOS.Inventory;
using CraftOS.Inventory.Contracts.V1;
using Xunit;
using static CraftOS.Inventory.RefillRules;

namespace CraftOS.Host.Tests;

public sealed class RefillTests
{
    private static readonly StockArticle Article = new(Guid.NewGuid(), Guid.NewGuid(), "E-24", "Schelle", "M8");

    private static StockBalance Stock(string free, string unit = "STK", bool enabled = true, string? total = null) =>
        new(Guid.NewGuid(), "NORD", Article, unit,
            new StockLimits(3, "2", "4", "12", enabled, "Fahrzeug", Guid.NewGuid(), DateTime.UnixEpoch),
            4, total ?? free, "0", free);

    [Theory]
    [InlineData("12", "0")]
    [InlineData("13", "0")]
    [InlineData("7.5", "4.5")]
    [InlineData("0", "12")]
    public void ComparesAvailableStockWithTheTargetEvenAboveReorder(string free, string gap) =>
        Assert.Equal(gap, StockRules.Format(Shortage(Stock(free))));

    [Fact]
    public void RespectsSourceMinimumCapacityTrackingAndUnit()
    {
        var source = Stock("5.5");
        var target = Stock("7");
        Assert.Equal(3.5m, Transferable(source, target, false));
        Assert.Equal(3m, Transferable(source, target, true));
        Assert.Equal(5m, Transferable(Stock("9"), target, false));
        Assert.Equal(0m, Transferable(source, Stock("7", "M"), false));
        Assert.Equal(0m, Transferable(Stock("1"), target, false));
        Assert.Equal(0m, Transferable(source, Stock("0", enabled: false), false));
        Assert.Equal(0.5m, Transferable(source, Stock("7", total: "999999999.499999"), false));
        Assert.Equal(0m, Transferable(source, target with { Article = Article with { VariantId = Guid.NewGuid() } }, false));
    }

    [Fact]
    public void RechecksBothPoliciesAndTheCurrentNeed()
    {
        var source = Stock("10");
        var target = Stock("7");
        var revisions = new RefillRevisions(3, 3);
        Check(source, "main", target, "vehicle", revisions, 5m, false);
        Check(source, "outside", target, "site", revisions, 1m, false);
        foreach (var old in new[] { revisions with { Source = 2 }, revisions with { Target = 1 } })
            Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() =>
                Check(source, "main", target, "vehicle", old, 1m, false)).Failure);
        Assert.Throws<ModuleException>(() => Check(source, "main", target, "vehicle", revisions, 5.01m, false));
        Assert.Throws<ModuleException>(() => Check(source, "vehicle", target, "site", revisions, 1m, false));
        Assert.Throws<ModuleException>(() => Check(source, "main", target, "outside", revisions, 1m, false));
    }

    [Fact]
    public void OrdinaryMoveKeepsTheOriginalRequestDigestInput()
    {
        var target = new MovementTarget(Guid.NewGuid(), Guid.NewGuid(), 3);
        Assert.Equal(JsonSerializer.Serialize(new { target.AccountId, target.PlaceId, target.Sequence }),
            JsonSerializer.Serialize(target));
        var request = new PostStockEntry(Guid.NewGuid(), 1, "move", "1", "Vorrat", Guid.NewGuid(), Unit: "STK",
            Target: target with { Refill = new RefillRevisions(2, 1) });
        MovementRules.Shape(request);
        Assert.Throws<ModuleException>(() => MovementRules.Shape(request with { Unit = null }));
        Assert.Throws<ModuleException>(() => MovementRules.Shape(request with
            { Kind = "rest", Order = new MovementOrder(Guid.NewGuid(), Guid.NewGuid()), Against = 1 }));
    }
}
