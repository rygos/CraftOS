using CraftOS.CRM.Contracts.V1;
using CraftOS.Projects;
using CraftOS.Projects.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ContractTests
{
    private static readonly DateOnly Day = new(2028, 2, 28);
    private static readonly SecurityNote Note = new(Guid.NewGuid(), DateTime.UnixEpoch, "Beleg 1");

    [Fact]
    public void TheLineAmountIsForTheFullQuantityAndIsNeverRoundedOnInput()
    {
        ContractPosition item = new(" Kabel ", "8.123400", "m", "15.1");
        var work = ContractRules.Work([item, item with { Net = "0.01" }], Day, "EUR");
        Assert.Equal("15.11", work.Net);
        Assert.Equal(new ContractPosition("Kabel", "8.1234", "m", "15.10"), work.Lines[0]);
        Assert.Throws<CustomerException>(() => ContractRules.Work([item with { Net = "15.005" }], Day, "EUR"));
        Assert.Throws<CustomerException>(() => ContractRules.Work([item with { Quantity = "0" }], Day, "EUR"));
        Assert.Throws<CustomerException>(() => ContractRules.Work([item, item with { Net = "999999999999999" }], Day, "EUR"));
    }

    [Fact]
    public void ADecreaseCanReachButNeverUndercutCommittedAmountsAndUsesCalendarDays()
    {
        ContractPosition item = new("Kabel", "5", "m", "16.40");
        var work = ContractRules.Work([item], new(2028, 3, 1), "EUR");
        ContractVersion prior = new(Guid.NewGuid(), 3, null, "A", work, DateTime.UnixEpoch, Guid.NewGuid(), null);
        OrderEntry order = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "AU-1", "Halle", DateTime.UnixEpoch);
        ProposeChange input = new(prior.Id, "Kürzung", "Bestand", Day, [item with { Net = "8.10" }]);
        ChangeSheet Compare(decimal limit) => ContractRules.Compare(Guid.NewGuid(), 4, order, "Bau", prior, input, limit);
        var sheet = Compare(8.10m);
        Assert.Equal("-8.30", sheet.Difference);
        Assert.Equal(-2, sheet.Days);
        Assert.Equal("16.40", sheet.Previous.Net);
        Assert.Equal("8.10", sheet.Proposed.Net);
        Assert.Throws<CustomerException>(() => Compare(8.11m));
    }

    [Fact]
    public void SubstitutionRequiresTheEntireAmountAndDurationAndAnUnusedGuarantee()
    {
        ContractRetention hold = new(Guid.NewGuid(), "19.40", Day, Day.AddDays(28), Note);
        ContractGuarantee guarantee = new(Guid.NewGuid(), "19.40", Day, hold.Until, Guid.NewGuid(), DateTime.UnixEpoch);
        Assert.True(RetentionRules.Covers(guarantee, hold, Day));
        Assert.False(RetentionRules.Covers(guarantee with { Amount = "19.39" }, hold, Day));
        Assert.False(RetentionRules.Covers(guarantee with { Until = hold.Until.AddDays(-1) }, hold, Day));
        Assert.False(RetentionRules.Covers(guarantee with { HoldId = Guid.NewGuid() }, hold, Day));
        Assert.False(RetentionRules.Covers(guarantee with { Returned = Note }, hold, Day));
        Assert.False(RetentionRules.Covers(guarantee, hold, Day.AddDays(-1)));
        Assert.False(RetentionRules.Covers(guarantee, hold, hold.Until.AddDays(1)));
    }

    [Fact]
    public void ReleasedFundsRemainPayableUntilTheSeparateReceipt()
    {
        ContractRetention hold = new(Guid.NewGuid(), "0.30", Day, Day, Note);
        ContractBalance Balance(ContractRetention entry, string paid) =>
            RetentionRules.Calculate(Day, "0.40", [entry], [], [new(paid, Day, Note)]);
        var unlocked = hold with { Release = Note };
        Assert.Equal("0.00", Balance(hold, "0.10").Payable);
        Assert.Equal("0.30", Balance(unlocked, "0.10").ReleasedUnpaid);
        Assert.Equal("0.30", Balance(unlocked, "0.10").Payable);
        Assert.Throws<CustomerException>(() => Balance(unlocked, "0.11"));
        var settled = Balance(unlocked with { Payout = Note, PaidOn = Day }, "0.10");
        Assert.Equal("0.40", settled.Collected);
        Assert.Equal("0.00", settled.Payable);
        Assert.Equal("0.00", settled.ReleasedUnpaid);
    }
}
