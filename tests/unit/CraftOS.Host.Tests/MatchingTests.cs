using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;
using static CraftOS.Purchasing.MatchingRules;

namespace CraftOS.Host.Tests;

public sealed class MatchingTests
{
    private static readonly DateOnly Day = new(2028, 2, 29);
    private static readonly DemandLine Demand = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "HH", "Holz",
        new(Guid.NewGuid(), "D-1", "Diele", "U-60", null), "4", "STK", "10.00", Day, "A-1",
        null, null, null, Guid.NewGuid(), DateTime.UnixEpoch);
    private static readonly PurchaseLine Line = new(1, Demand, "40.00");
    private static readonly BilledItem Bill = new("1", "Diele", "4", "C62", "1", "10", "40.00");
    private static readonly ReceiptPart First = new(Guid.NewGuid(), "LS-1", 1, "1.25");
    private static readonly ReceiptPart Last = new(Guid.NewGuid(), "LS-1", 2, "2.75");
    private static readonly PurchaseDiscount Agreement = new("Rahmen", 1, "12.5", "frei Haus");

    [Theory]
    [InlineData("D-1", true)]
    [InlineData("diele", true)]
    [InlineData("U-60", true)]
    [InlineData("U-6", false)]
    [InlineData("Diele kurz", false)]
    public void OnlyExactReferencesIdentifyAnArticle(string name, bool expected) =>
        Assert.Equal(expected, RefersTo(Bill with { Name = name }, Line));

    [Fact]
    public void SplitReceiptIsConsumedOnlyUpToTheInvoicedQuantity()
    {
        var half = Bill with { Quantity = "2", Net = "20.00" };
        var parts = Compare(half, Line, null, [First, Last], []);
        Assert.Null(parts.Problem);
        Assert.Equal(new[] { First, Last with { Quantity = "0.75" } }, parts.Deliveries);
        Assert.Equal("4", parts.Available);
        Assert.Equal("quantity", Compare(Bill, Line, null, [First, Last], [parts]).Problem);
        var second = Compare(half, Line, null, [Last with { Quantity = "2" }], [parts]);
        Assert.Null(second.Problem);
        Assert.Equal("2", second.Invoiced);
        Assert.Equal("2", Assert.Single(second.Deliveries!).Quantity);
    }

    [Fact]
    public void QuantityAloneCannotEstablishAPriceOrUnitMatch()
    {
        Assert.Equal("receipt", Compare(Bill, Line, null, [First], []).Problem);
        Assert.Equal("unit", Compare(Bill with { Unit = "KGM" }, Line, null, [First, Last], []).Problem);
        var incorrect = Compare(Bill with { Price = "10.001" }, Line, null, [First, Last], []);
        Assert.Equal("price", incorrect.Problem);
        Assert.Equal("40.00", incorrect.ExpectedNet);
        Assert.Null(Compare(Bill with { Price = "875", Basis = "100", Net = "35.00" },
            Line with { Net = "35.00" }, Agreement, [First, Last], []).Problem);
    }

    [Fact]
    public void ShopPricesKeepTheirBasisAndDoNotReceiveASecondDiscount()
    {
        var offer = new ShopOrigin(Guid.NewGuid(), 1, Day, "1.005", "3", null);
        var ordered = Line with { Demand = Demand with { ShopSource = offer }, Net = "1.34" };
        var bill = Bill with { Quantity = "3", Price = "1.005", Basis = "3", Net = "1.01" };
        var part = Compare(bill, ordered, Agreement, [First, Last], []);
        Assert.Null(part.Problem);
        Assert.Equal("1.01", part.ExpectedNet);
        var remainder = bill with { Quantity = "1", Net = "0.34" };
        Assert.Equal("price", Compare(remainder, ordered, Agreement, [Last], [part]).Problem);
    }
}
