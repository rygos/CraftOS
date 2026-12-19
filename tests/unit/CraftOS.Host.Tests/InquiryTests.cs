using CraftOS.Catalog.Contracts.V1;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class InquiryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly InquirySupplier Supplier = new(Guid.NewGuid(), "NW", "Nordwerk", "RO-15", "partner");
    private static readonly PriceQuestion Question = new(Guid.NewGuid(), "RO-15", "STD", "12", "MTR", "EUR");
    private static readonly PriceReply Reply = new(Question, Now, "BUND", 2, "32.50", "12");
    private static readonly PackView[] Packs = [new("MTR", "1"), new("BUND", "5"), new("TEIL", "0.5")];

    private static SupplierAnswer Evaluate(PriceReply reply) => InquiryRules.Evaluate(Supplier, Question, reply, Packs, Now);

    [Fact]
    public void ComparesOnBaseUnitWithPackAndSupplierPriceQuantity()
    {
        var offer = Assert.IsType<InquiryOffer>(Evaluate(Reply).Offer);
        Assert.True(offer.Complete);
        Assert.Equal("10", offer.BaseQuantity);
        Assert.Equal("3.25", offer.UnitNet);
        Assert.Equal("39.00", offer.TotalNet);
        Assert.Equal("12", offer.Available);
        Assert.Equal(Now.AddMinutes(2), offer.ExpiresAt);
        var small = Assert.IsType<InquiryOffer>(Evaluate(Reply with { Available = "0", Pack = "TEIL" }).Offer);
        Assert.False(small.Complete);
        Assert.Equal("0", small.Available);
        Assert.Equal("390.00", small.TotalNet);
    }

    [Theory]
    [InlineData("87.45", 25, "12", "3.498", "41.98")]
    [InlineData("1", 3, "3", "0.33333333333333", "1.00")]
    [InlineData("1.005", 1, "1", "1.005", "1.01")]
    [InlineData("0.0149", 1, "1000", "0.0149", "14.90")]
    [InlineData("29.500", 10, "0.5", "2.95", "1.48")]
    public void RoundsOnceForTheEntireRequirement(string price, int basis, string count, string unit, string total)
    {
        var query = Question with { Quantity = count };
        var answer = InquiryRules.Evaluate(Supplier, query, new(query, Now, "MTR", basis, price, "0.25"), Packs, Now);
        var offer = Assert.IsType<InquiryOffer>(answer.Offer);
        Assert.Equal(unit, offer.UnitNet);
        Assert.Equal(total, offer.TotalNet);
        Assert.False(offer.Complete);
    }

    [Fact]
    public void RequiresEveryFieldOfTheOriginalRequest()
    {
        foreach (var other in new[]
        {
            Question with { RequestId = Guid.Empty }, Question with { RequestId = Guid.NewGuid() },
            Question with { Article = "OTHER" }, Question with { Variant = "XL" },
            Question with { Quantity = "2" }, Question with { Currency = "CHF" }, Question with { Unit = "PCE" }
        })
        {
            var answer = Evaluate(Reply with { Request = other });
            Assert.Equal("invalid", answer.Problem);
            Assert.Null(answer.Offer);
            Assert.Equal(Question.RequestId, answer.RequestId);
        }
    }

    [Fact]
    public void AStaleOrFutureOfferNeverProvidesAPriceOrAvailability()
    {
        Assert.NotNull(Evaluate(Reply with { AsOf = Now.AddSeconds(-119) }).Offer);
        foreach (var old in new[] { Now.AddMinutes(-2), Now.AddYears(-1), DateTimeOffset.MinValue })
        {
            var answer = Evaluate(Reply with { AsOf = old });
            Assert.Null(answer.Offer);
            Assert.Equal("expired", answer.Problem);
        }
        Assert.Null(Evaluate(Reply with { AsOf = Now.AddSeconds(1) }).Offer);
    }

    [Theory]
    [InlineData("0", 1, "1", "MTR")]
    [InlineData("1.00001", 1, "1", "MTR")]
    [InlineData("12.34", 0, "0", "MTR")]
    [InlineData("12.34", 200001, "0", "BUND")]
    [InlineData("12.34", 1, "-1", "BUND")]
    [InlineData("12.34", 1, "1e2", "MTR")]
    [InlineData("12.34", 1, "0.0000001", "MTR")]
    [InlineData("12.34", 1, "9", "ROLL")]
    [InlineData("0.0001", 100, "1", "MTR")]
    [InlineData("100000000", 1, "9", "MTR")]
    public void InvalidAmountsOrUnknownFactorsDiscardTheWholeAnswer(string price, int basis, string stock, string pack)
    {
        var result = Evaluate(Reply with { NetPrice = price, PriceQuantity = basis, Available = stock, Pack = pack });
        Assert.Equal("invalid", result.Problem);
        Assert.Null(result.Offer);
    }
}
