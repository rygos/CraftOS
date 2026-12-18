using CraftOS.Context;
using CraftOS.Inventory;
using CraftOS.Purchasing;
using CraftOS.Purchasing.Contracts.V1;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed class ClaimTests
{
    [Fact]
    public void ReturnRemovesOnlyTheMatchingReceiptEvenAfterSplittingItsRemainder()
    {
        var account = Guid.NewGuid();
        var other = Guid.NewGuid();
        var queue = new ReceiptQueue();
        queue.Add([new(account, 1, 4), new(account, 2, 1), new(other, 2, 6), new(account, 2, 2)]);
        queue.Remove(1);
        queue.RemoveOrigin(new(account, 2, 2));
        Assert.Equal([new ReceiptShare(account, 1, 3), new(other, 2, 6), new(account, 2, 1)], queue.Remaining);
        Assert.Equal(new ReceiptShare(account, 1, 2), Assert.Single(queue.Remove(2)));
        Assert.Throws<ModuleException>(() => queue.RemoveOrigin(new(account, 2, 2)));
    }

    [Theory]
    [InlineData("open", "credit")]
    [InlineData("open", "approve")]
    [InlineData("returned", "cancel")]
    [InlineData("cancelled", "credit")]
    [InlineData("approved", "approve")]
    [InlineData("declined", "approve")]
    [InlineData("review", "credit")]
    public void PreventsSkippingOrReopeningSteps(string status, string action) =>
        Assert.Throws<ModuleException>(() => ClaimRules.CheckChange(status, action, false));

    [Fact]
    public void TheCreditAuthorCannotDecideAndADeclineAllowsCorrection()
    {
        ClaimRules.CheckChange("returned", "credit", false);
        foreach (var action in new[] { "approve", "decline" })
        {
            Assert.Throws<ModuleException>(() => ClaimRules.CheckChange("review", action, true));
            ClaimRules.CheckChange("review", action, false);
        }
        ClaimRules.CheckChange("declined", "credit", true);
    }

    [Fact]
    public void ASeparateDecisionCannotReplaceTheSubmittedAmount()
    {
        var proposal = new ChangeClaim(Guid.NewGuid(), 0, "credit", " Geprüft ", "gs-54", "18.5");
        var credit = ClaimRules.Normalize(proposal);
        Assert.Equal(("Geprüft", "GS-54", "18.50"), (credit.Reason, credit.Reference, credit.Net));
        foreach (var net in new[] { "0", "-2", "18.005", "1e2", "" })
            Assert.Throws<ModuleException>(() => ClaimRules.Normalize(proposal with { Net = net }));
        Assert.Throws<ModuleException>(() => ClaimRules.Normalize(proposal with { Action = "approve" }));
        Assert.Throws<ModuleException>(() => ClaimRules.Normalize(proposal with { Action = "dispatch" }));
    }
}
