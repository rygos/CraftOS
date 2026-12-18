using CraftOS.Context;
using CraftOS.Inventory;
using CraftOS.Inventory.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ReservationTests
{
    private static HeldStock Hold(string quantity, string picked, string? serial = null) =>
        new(Guid.NewGuid(), 3, Guid.NewGuid(), new(Guid.NewGuid(), Guid.NewGuid(), "AU-300"),
            quantity, serial, null, quantity, picked, "0", "0", "Montage", DateTime.UnixEpoch);

    [Theory]
    [InlineData("pick", "3.25", "0", "3.25")]
    [InlineData("put-back", "2.5", "0", "-2.5")]
    [InlineData("issue", "2.5", "-2.5", "-2.5")]
    [InlineData("release", "3.25", "-3.25", "0")]
    public void SeparatesPickedStockFromTheOutstandingQuantity(string action, string input, string held, string picked)
    {
        var change = ReservationRules.Change(Hold("5.75", "2.5"), action, StockRules.Read(input));
        Assert.Equal(held, StockRules.Format(change.Held));
        Assert.Equal(picked, StockRules.Format(change.Picked));
    }

    [Theory]
    [InlineData("pick", "3.250001")]
    [InlineData("release", "3.250001")]
    [InlineData("issue", "2.500001")]
    [InlineData("put-back", "2.500001")]
    [InlineData("issue", "0")]
    [InlineData("other", "1")]
    public void CannotSpendAnotherPartOfTheReservation(string action, string input) =>
        Assert.Throws<ModuleException>(() => ReservationRules.Change(Hold("5.75", "2.5"), action, StockRules.Read(input)));

    [Fact]
    public void SerializedItemsCannotBeSplitOrSentBeforePicking()
    {
        var item = Hold("1", "0", "S-14");
        Assert.Throws<ModuleException>(() => ReservationRules.Change(item, "pick", 0.5m));
        Assert.Throws<ModuleException>(() => ReservationRules.Change(item, "issue", 1m));
        Assert.Equal((-1m, -1m), ReservationRules.Change(item with { Picked = "1" }, "issue", 1m));
    }
}
