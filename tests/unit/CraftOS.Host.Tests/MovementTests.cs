using CraftOS.Context;
using CraftOS.Inventory;
using CraftOS.Inventory.Contracts.V1;
using Xunit;
using static CraftOS.Inventory.MovementRules;

namespace CraftOS.Host.Tests;

public sealed class MovementTests
{
    [Fact]
    public void FifoCarriesReceiptSharesAcrossPlacesAndReturnsOnlyUnusedPortions()
    {
        var a = new ReceiptShare(Guid.NewGuid(), 1, 3.125m);
        var b = new ReceiptShare(Guid.NewGuid(), 3, 5m);
        var queue = new ReceiptQueue();
        queue.Add([a, b]);
        var issue = queue.Remove(4m);
        Assert.Equal([a, b with { Quantity = 0.875m }], issue);
        Assert.Equal(b with { Quantity = 4.125m }, Assert.Single(queue.Remaining));
        Assert.Equal([a with { Quantity = 0.125m }, b with { Quantity = 0.5m }], ReturnShares(issue, 3m, 0.625m));
        Assert.Throws<ModuleException>(() => ReturnShares(issue, 3.625m, 0.375001m));
        Assert.Throws<ModuleException>(() => queue.Remove(4.125001m));
    }

    [Fact]
    public void CorrectingTheMostRecentReceiptPreservesOlderCosts()
    {
        var prior = new ReceiptShare(Guid.NewGuid(), 2, 1.5m);
        var latest = prior with { Sequence = 3, Quantity = 0.5m };
        var queue = new ReceiptQueue();
        queue.Add([prior, latest]);
        Assert.Equal(latest, Assert.Single(queue.Remove(0.5m, true)));
        Assert.Equal(prior, Assert.Single(queue.Remaining));
    }

    [Theory]
    [InlineData("1.005", "1.01")]
    [InlineData("1.004999", "1.00")]
    [InlineData("999999.999999", "1000000.00")]
    [InlineData("0", "0.00")]
    public void HandlesNetCostsInDecimal(string price, string display) => Assert.Equal(display, Money(Cost(price)));

    [Theory]
    [InlineData("1000000")]
    [InlineData("1,99")]
    [InlineData("1.0000001")]
    [InlineData("-0.01")]
    public void RejectsUnsupportedCosts(string price) => Assert.Throws<ModuleException>(() => Cost(price));

    [Fact]
    public void ChecksBothTagsAndTheSerialQuantity()
    {
        var rule = new TrackingInfo(1, true, true, "Prüfteile", Guid.NewGuid(), DateTime.UnixEpoch);
        Assert.Equal("S-23", Label(" s-23 "));
        CheckLabels(rule, "S-23", "B-18", 1m);
        CheckLabels(rule with { Serial = false }, null, "B-18", 1.5m);
        Assert.Throws<ModuleException>(() => CheckLabels(rule, null, "B-18", 1m));
        Assert.Throws<ModuleException>(() => CheckLabels(rule, "S-23", null, 1m));
        Assert.Throws<ModuleException>(() => CheckLabels(rule, "S-23", "B-18", 0.5m));
        Assert.Throws<ModuleException>(() => CheckLabels(null, "S-23", null, 1m));
        Assert.Throws<ModuleException>(() => Label(" "));
    }

    [Fact]
    public void RequestShapeCannotMixTransferSupplierOrOrderOperations()
    {
        var target = new MovementTarget(Guid.NewGuid(), Guid.NewGuid(), 0);
        var input = new PostStockEntry(Guid.NewGuid(), 1, "move", "2", "Werkstatt", Guid.NewGuid(), Target: target);
        Shape(input);
        Assert.Throws<ModuleException>(() => Shape(input with { Target = null }));
        Assert.Throws<ModuleException>(() => Shape(input with { Kind = "in" }));
        Assert.Throws<ModuleException>(() => Shape(input with { SupplierId = Guid.NewGuid() }));
        Assert.Throws<ModuleException>(() => Shape(input with { Kind = "rest", Against = 1 }));
        Assert.Throws<ModuleException>(() => Shape(input with { Order = new(Guid.NewGuid(), Guid.NewGuid()) }));
    }
}
