using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Host.Tests;

public sealed class SupplierTests
{
    private static readonly DateOnly Day = new(2028, 2, 29);
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateTime Now = DateTime.UnixEpoch;
    private static SetAgreement Contract => new(0, "R-1", Day, Day, "7.50", "Frei Haus", "Erstvertrag", false);

    [Theory]
    [InlineData(1, 23)]
    [InlineData(7, 22)]
    public void OrderAndReviewShareTheBerlinDateAtMidnight(int month, int hour)
    {
        var midnight = new DateTime(2026, month, 5, hour, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateOnly(2026, month, 5), BusinessDay(midnight.AddSeconds(-1)));
        Assert.Equal(new DateOnly(2026, month, 6), BusinessDay(midnight));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("100")]
    [InlineData("7.125")]
    [InlineData("7,50")]
    [InlineData("7.")]
    [InlineData(".2")]
    [InlineData("3e1")]
    [InlineData("+5")]
    [InlineData(null)]
    public void ContractRequiresAnExactPercentageBelowOneHundred(string? discount) =>
        Assert.Equal(Failure.Invalid, Assert.Throws<ModuleException>(() =>
            Agreement(Contract with { Discount = discount }, [], Actor, Now)).Failure);

    [Fact]
    public void ReplacingThePeriodRemovesThePreviousIntervalEvenInUnsortedHistory()
    {
        var original = Agreement(Contract, [], Actor, Now);
        var next = Agreement(Contract with { Reference = "r-1", Revision = 1, ValidFrom = Day.AddDays(1),
            ValidThrough = Day.AddDays(1), Discount = "0" }, [original], Actor, Now);
        Assert.Null(Effective([original, next], Day));
        Assert.Equal("0.00", Effective([next, original], Day.AddDays(1))?.Discount);
        var other = Agreement(Contract with { Reference = "R-2", Discount = "99.99" }, [next, original], Actor, Now);
        Assert.Equal(other, Effective([next, other, original], Day));
        Assert.Equal(Failure.Conflict, Assert.Throws<ModuleException>(() => Agreement(
            Contract with { Revision = 2 }, [next, other, original], Actor, Now)).Failure);
    }

    [Fact]
    public void WithdrawalCannotAlterOriginalTermsOrWithdrawTwice()
    {
        var original = Agreement(Contract, [], Actor, Now);
        var close = Contract with { Revision = 1, Withdrawn = true };
        Assert.Throws<ModuleException>(() => Agreement(close with { Terms = "Andere Fracht" }, [original], Actor, Now));
        var end = Agreement(close, [original], Actor, Now);
        Assert.Throws<ModuleException>(() => Agreement(close with { Revision = 2 }, [original, end], Actor, Now));
        Assert.Null(Effective([end, original], Day));
    }

    [Fact]
    public void BackdatedReviewsDoNotOverrideNewerDatesAndTiesUseTheLatestRevision()
    {
        var entry = new RateSupplier(0, Day, 1, 5, 5, "Sortiment");
        var first = Rating(entry, Day, Actor, Now);
        var correction = Rating(entry with { Revision = 1, Service = 1 }, Day, Actor, Now);
        var late = Rating(entry with { Revision = 2, RatedOn = Day.AddDays(-1) }, Day, Actor, Now);
        Assert.Equal(3.67m, first.Score);
        Assert.Equal(2.33m, correction.Score);
        Assert.Equal(correction, RatedOn([late, first, correction], Day));
        Assert.Equal(late, RatedOn([first, correction, late], Day.AddDays(-1)));
        Assert.Throws<ModuleException>(() => Rating(entry with { Service = 6 }, Day, Actor, Now));
        Assert.Throws<ModuleException>(() => Rating(entry with { Punctuality = 0 }, Day, Actor, Now));
    }
}
