using CraftOS.Context;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;
using static CraftOS.Purchasing.PurchaseRules;

namespace CraftOS.Host.Tests;

public sealed class PurchaseTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Supplier = Guid.NewGuid();
    private static readonly DateOnly Day = new(2028, 2, 29);
    private static readonly AddDemand Input = new(Guid.NewGuid(), Supplier, " u-60 ", "10", Day,
        "stk", "4", "A-1", null);
    private static readonly DemandLine Line = new(Guid.NewGuid(), Input.RequestId, Supplier, "HH", "Holz",
        new(Guid.NewGuid(), "1", "Diele", "U-60", null), "4", "STK", "10.00", Day, "A-1",
        null, null, null, Actor, DateTime.UnixEpoch);
    private static readonly PurchaseParty Party = new(Supplier, "HH", "Holz", 1);

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1000000000000")]
    [InlineData("1.125")]
    [InlineData("7,50")]
    [InlineData("7.")]
    [InlineData(".2")]
    [InlineData("3e1")]
    [InlineData("0")]
    [InlineData(null)]
    public void PricesUsePositiveDecimalCents(string? value) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() => Money(value)).Failure);

    [Fact]
    public void EveryLineHasExactlyOneOriginAndANormalizedUnit()
    {
        Assert.True(Matches(Line, Normalize(Input)));
        Assert.Throws<ModuleException>(() => Normalize(Input with { Warehouse = null }));
        Assert.Throws<ModuleException>(() => Normalize(Input with { Unit = "EUR" }));
        Assert.Throws<ModuleException>(() => Normalize(Input with { ReleasePlan = true }));
        Assert.Throws<ModuleException>(() => Normalize(Input with { Project = new(Actor, Guid.NewGuid(), null, null) }));
        Assert.Equal("1.000001", Quantity("1.000001"));
        Assert.Throws<ModuleException>(() => Quantity("1.0000001"));
    }

    [Fact]
    public void RoundedDiscountedLinesSumExactlyAndKeepTheirPosition()
    {
        var row = Line with { UnitNet = "0.10", Quantity = "1" };
        var other = row with { Id = Guid.NewGuid() };
        var order = Compose(1, Day, null, Party, new("RV-1", 1, "5.00", "Frei Haus"), [row, other]);
        Assert.Equal("0.20", order.Net);
        Assert.Equal(2, order.Lines[1].Position);
        Assert.Equal(other, order.Lines[1].Demand);
        Assert.Throws<ModuleException>(() => Compose(1, Day.AddDays(1), null, Party, null, [row]));
        Assert.Throws<ModuleException>(() => Compose(1, Day, null, Party, null, [row, row]));
        Assert.Throws<ModuleException>(() => Compose(1, Day, null, Party, null, [row with { SupplierId = Actor }]));
        Assert.Throws<ModuleException>(() => LineNet("999999999.999999", "999999999999.99", "99.99"));
        Assert.Throws<ModuleException>(() => LineNet("0.001", "0.01", null));
    }

    [Fact]
    public void ATestMailboxCannotBeEnabledThroughTheOrderBody()
    {
        var office = new TestSupplierMailbox(false);
        var order = new PurchaseFile(Guid.NewGuid(), "B-01", Guid.NewGuid(), [Compose(1, Day, null, Party, null, [Line])],
            [new(2, 1, "approved", Actor, DateTime.UnixEpoch, "Geprüft", null, null)], null, null,
            new(true, true, true, true, true, true, true, true, true));
        Assert.Equal(Failure.Forbidden, Assert.Throws<ModuleException>(() =>
            office.Prepare(order, new(2, 1, Supplier, true), DateTime.UnixEpoch)).Failure);
    }
}
