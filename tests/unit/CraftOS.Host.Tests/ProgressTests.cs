using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static InvoiceTerms Single() => Plan() with { Months = 0, Until = null };

    private static InvoiceTerms Stage(InvoiceTerms source, string kind, string? net, ProgressAccount account) =>
        ProgressRules.Settle(source, new(kind, net, "Vereinbarter Abschnitt", account.Items.Select(i => i.Id).ToArray(),
            account.Digest, true), account);

    private static InvoiceRecord Original(InvoiceTerms terms, int index = 1) =>
        new(Guid.NewGuid(), "RE-" + index, index, Guid.NewGuid(), index, Start, Start.AddDays(10), terms, null, Actor, DateTime.UnixEpoch);

    private static InvoicePayment Paid(InvoiceRecord invoice, string gross) =>
        new(Guid.NewGuid(), invoice.Id, "ZU-" + gross, Start, gross, Actor, DateTime.UnixEpoch);

    [Fact]
    public void TheHalfCentAndTwoReceiptsReduceTheFinalAmountOnce()
    {
        var source = Single();
        var advance = Original(Stage(source, "advance", "0.50", ProgressRules.Account([], [])));
        var account = ProgressRules.Account([advance], [Paid(advance, "0.21"), Paid(advance, "0.39")]);
        var final = Stage(source, "final", null, account);
        Assert.Equal("0.50", final.Settlement!.CreditNet);
        Assert.Equal("0.10", final.Settlement.CreditTax);
        Assert.Equal("11.90", final.Totals.Payable);
        Assert.Equal("12.50", final.Totals.Gross);
        Assert.Equal("0.00", account.OpenGross);
        Assert.Equal("0.60", account.PaidGross);
    }

    [Fact]
    public void UnpaidInstalmentsAreReplacedAndPartialServicesKeepTheirOwnBalance()
    {
        var terms = Single();
        var first = Original(Stage(terms, "instalment", "1.00", ProgressRules.Account([], [])));
        var partial = Original(Stage(terms, "partial", "3.00", ProgressRules.Account([first], [])), 2);
        Assert.Equal("3.57", partial.Terms.Totals.Payable);
        var paid = Paid(partial, "1.19");
        var account = ProgressRules.Account([first, partial], [paid]);
        Assert.True(account.Items[0].Superseded);
        Assert.Equal("0.00", account.Items[0].OpenGross);
        Assert.Equal("2.38", account.OpenGross);
        var final = Stage(terms, "final", null, account);
        Assert.Equal("7.50", final.Totals.Net);
        Assert.Equal("8.93", final.Totals.Payable);
        Assert.Equal("0.00", final.Settlement!.CreditGross);
        Assert.Equal("11.31", final.Settlement.OpenGross);
        Assert.Throws<ModuleException>(() => ProgressRules.Account([partial, partial], []));
        Assert.Throws<ModuleException>(() => ProgressRules.Account([partial], [paid, paid]));
        Assert.Throws<ModuleException>(() => ProgressRules.Account([first], [paid]));
    }

    [Fact]
    public void AFullAdvanceAllowsAPaidFinalButNoFurtherClaim()
    {
        var terms = Single();
        var first = Original(Stage(terms, "advance", "10.50", ProgressRules.Account([], [])));
        var receipt = Paid(first, "12.50");
        var account = ProgressRules.Account([first], [receipt]);
        var final = Original(Stage(terms, "final", null, account), 2);
        Assert.Equal("0.00", final.Terms.Totals.Payable);
        Assert.Throws<ModuleException>(() => Stage(terms, "instalment", "5.00", account));
        Assert.Throws<ModuleException>(() => Stage(terms, "final", null, ProgressRules.Account([first, final], [receipt])));
    }

    [Fact]
    public void ContextAndChronologyCannotBeEditedAroundTheCalculation()
    {
        var empty = ProgressRules.Account([], []);
        var terms = Single();
        var first = Original(Stage(terms, "instalment", "6.00", empty));
        var account = ProgressRules.Account([first], []);
        Assert.Throws<ModuleException>(() => Stage(Plan(), "advance", "1.00", empty));
        Assert.Throws<ModuleException>(() => Stage(terms, "partial", "10.50", empty));
        Assert.Throws<ModuleException>(() => Stage(terms, "final", null, empty));
        Assert.Throws<ModuleException>(() => Stage(terms, "advance", "7.00", account));
        Assert.Throws<ModuleException>(() => Stage(terms, "instalment", "6.00", account));
        Assert.Throws<ModuleException>(() => Stage(terms, "partial", "5.00", account));
        Assert.Throws<ModuleException>(() => Stage(terms, "final", "8.00", account));
        Assert.Throws<ModuleException>(() => Stage(terms with { ServiceDate = Start.AddDays(-1) }, "final", null, account));
        Assert.Throws<ModuleException>(() => Stage(terms with { Totals = InvoiceRules.Totals("10.50", 700) }, "final", null, account));
        var input = new ProgressDraft("final", null, "Abnahme", [first.Id], account.Digest, true);
        Assert.Throws<ModuleException>(() => ProgressRules.Settle(terms, input with { PreviousIds = [first.Id, first.Id] }, account));
        Assert.Throws<ModuleException>(() => ProgressRules.Settle(terms, input with { BalanceDigest = null }, account));
        Assert.Throws<ModuleException>(() => ProgressRules.Settle(terms, input with { Confirmed = false }, account));
    }

    [Fact]
    public void PaymentAmountsAndReferencesHaveCanonicalBounds()
    {
        foreach (var value in new[] { null, "0.00", ".4", "-5", "1.002", "1.0.0", "1,23", "1e2", "1.", "12 34" })
            Assert.Throws<ModuleException>(() => ProgressRules.PositiveAmount(value));
        Assert.Equal(17.80m, ProgressRules.PositiveAmount("17.8"));
        Assert.Equal("VK-1/52.2", ProgressRules.Reference(" vk-1/52.2 "));
        foreach (var number in new[] { "", "X Z", ":#", "-A", "H\rJ" })
            Assert.Throws<ModuleException>(() => ProgressRules.Reference(number));
    }
}
