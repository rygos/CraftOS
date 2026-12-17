using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static PaymentEvent Event(long revision, string kind, string? amount = null) =>
        new(revision, Guid.NewGuid(), kind, Actor, DateTime.UnixEpoch, Start, Amount: amount);

    [Fact]
    public void DiscountRoundsHalfCentsOnceAndRequiresOneFullTimelyReceipt()
    {
        var terms = Single();
        var plan = PaymentRules.Validate(new("discount", 3, 100), terms);
        var bill = Original(terms with { Plan = plan });
        var day = Start.AddDays(3);
        var claim = PaymentRules.Claim(bill, plan, [], day);
        Assert.Equal("12.37", claim.PayNow);
        Assert.Equal("0.13", PaymentRules.Allowance(claim, "12.37", day));
        Assert.Null(PaymentRules.Allowance(claim, "12.36", day));
        Assert.Null(PaymentRules.Allowance(claim, "12.37", day.AddDays(1)));
        Assert.Throws<ModuleException>(() => PaymentRules.Allowance(claim, "12.51", day));
        var after = PaymentRules.Claim(bill, plan, [Event(1, "receipt", "0.05")], day);
        Assert.False(after.Discount!.Available);
        Assert.Equal("12.45", after.PayNow);
        Assert.Null(PaymentRules.Allowance(after, "12.37", day));
        Assert.Equal("#SKONTO#TAGE=3#PROZENT=1.00#\n", PaymentRules.StructuredTerms(bill));
    }

    [Fact]
    public void InstalmentsCoverEveryCentWithDistinctDeadlinesEvenAcrossLeapDay()
    {
        var terms = Single();
        var plan = PaymentRules.Validate(new("instalments", Instalments:
            [new(10, "4"), new(29, "4.5"), new(42, "4.00")]), terms);
        var bill = Original(terms with { Plan = plan });
        var claim = PaymentRules.Claim(bill, plan, [Event(1, "receipt", "2.01")], Start.AddDays(30));
        Assert.Equal(new DateOnly(2028, 2, 29), claim.Rates[1].DueOn);
        Assert.Equal("6.49", claim.Overdue);
        Assert.Equal("6.49", claim.PayNow);
        Assert.Equal("10.49", claim.Open);
        Assert.Equal(Start.AddDays(42), PaymentRules.Due(bill.Terms, Start));
        var paid = PaymentRules.Claim(bill, plan, [Event(1, "receipt", "8.50")], Start.AddDays(42));
        Assert.Equal("0.00", paid.Overdue);
        Assert.Equal("4.00", paid.PayNow);
        Assert.Equal(paid.Rates[2].DueOn, paid.DueOn);
    }

    [Fact]
    public void BothElectronicReadersKeepDiscountAndInstalmentConditionsForDisplayOnly()
    {
        foreach (var plan in new PaymentPlan[] { new("discount", 3, 100),
            new("instalments", Instalments: [new(10, "7.00"), new(30, "5.50")]) })
        {
            var bill = ElectronicExample() with { Terms = Single() with { Plan = plan } };
            var ubl = ElectronicRules.Inspect("ubl", UblInvoice.Write(bill), "Beispiel");
            var cii = ElectronicRules.Inspect("zugferd", CiiInvoice.Write(bill), "Beispiel");
            Assert.Equal(PaymentRules.StructuredTerms(bill)?.TrimEnd(), ubl.Invoice?.PaymentTerms);
            Assert.Equal(ubl.Invoice?.PaymentTerms, cii.Invoice?.PaymentTerms);
            Assert.Equal("12.50", cii.Invoice?.Payable);
        }
    }

    [Fact]
    public void UnsupportedOrAmbiguousTermsNeverReplaceAnAgreement()
    {
        var invalid = new PaymentPlan[] {
            new("other"), new("discount", 0, 100), new("discount", 31, 100), new("discount", 10, 0),
            new("discount", 10, 10000), new("discount", 10, 1), new("discount", 2, 300, []),
            new("instalments", Instalments: [new(5, "12.50")]),
            new("instalments", Instalments: [new(5, "7.50"), new(5, "5.00")]),
            new("instalments", Instalments: [new(1, "7.50"), new(2, "4.99")]),
            new("instalments", Instalments: [new(1, "7.50"), new(731, "5.00")]),
            new("instalments", Instalments: [new(1, "7.50"), null!]),
            new("instalments", Instalments: [new(1, "7.005"), new(2, "5.495")]),
        };
        foreach (var plan in invalid) Assert.Throws<ModuleException>(() => PaymentRules.Validate(plan, Single()));
        Assert.Throws<ModuleException>(() => PaymentRules.Validate(new("discount", 3, 100), Plan()));
        Assert.Throws<ModuleException>(() => PaymentRules.Validate(new("discount", 3, 100),
            Stage(Single(), "partial", "5", ProgressRules.Account([], []))));
        foreach (var delay in new CollectionSchedule[] { new(0, 2, 3), new(1, 1, 3), new(2, 3, 2), new(1, 2, 366) })
            Assert.Throws<ModuleException>(() => PaymentRules.Schedule(delay));
    }

    [Fact]
    public void ADelayedReminderNeverMakesTheNextStepDueOnTheSameDay()
    {
        var doc = Original(Single());
        var setup = Event(1, "schedule") with { Schedule = new(1, 5, 10) };
        var day = Start.AddDays(59);
        PaymentView State(params PaymentEvent[] events) => PaymentHistory.Project(doc, "", [setup, .. events],
            day, false, false, true);
        var first = PaymentHistory.Reminder(doc, State());
        var sent = Event(2, "remind") with { Notice = first, BusinessDate = day };
        Assert.Equal(day.AddDays(1), State(sent).NextDate);
        Assert.Throws<ModuleException>(() => PaymentHistory.Reminder(doc, State(sent)));
        Assert.Throws<ModuleException>(() => PaymentHistory.Reminder(doc, State(Event(2, "hold"))));
        Assert.Throws<ModuleException>(() => PaymentHistory.Reminder(doc, State(Event(2, "intent"))));
        Assert.Throws<ModuleException>(() => PaymentHistory.Reminder(doc, State(Event(2, "receipt", "12.50"))));
    }

    [Fact]
    public void InvalidBankDetailsOrAmountsCannotProduceATransferCode()
    {
        var terms = Single();
        var seller = terms.Rule.Seller;
        BankTransfer Slip(InvoiceSeller bank, string amount = "12.50") => PaymentRules.Transfer(
            Original(terms with { Rule = terms.Rule with { Seller = bank } }), amount);
        foreach (var bad in new[] { "", "BANK", "DE78000000001234567890", "DE7900000000123456789" })
        {
            var slip = Slip(seller with { Iban = bad });
            Assert.Null(slip.Payload);
            Assert.Equal("iban", slip.Error);
        }
        Assert.Equal("amount", Slip(seller, "0.00").Error);
        Assert.Null(Slip(seller, "1000000000.00").Payload);
        Assert.Null(Slip(seller with { Name = new string('A', 71) }).Payload);
        Assert.Null(Slip(seller with { Name = "Hafen\nKiel" }).Payload);
        Assert.Equal("BCD\n002\n1\nSCT\n\nWerft\nDE79000000001234567890\nEUR12.50\n\n\nRE-1", Slip(seller).Payload);
    }

    [Fact]
    public void ProviderConfirmationsAreScopedToOneAccountOneCompanyAndOneDocument()
    {
        var provider = new TestPayments(true);
        var tenant = Guid.NewGuid();
        var company = Guid.NewGuid();
        var bill = Original(Single());
        var intent = Event(1, "intent", "12.50") with { Channel = "online" };
        var view = PaymentHistory.Project(bill, "", [intent], Start, false, false, true);
        var input = new TestPaymentReply(intent.Id, "confirmed", true);
        var reply = provider.Issue(tenant, company, bill.Id, view, input);
        provider.Verify(tenant, company, bill.Id, reply);
        Assert.Throws<ModuleException>(() => provider.Verify(Guid.NewGuid(), company, bill.Id, reply));
        Assert.Throws<ModuleException>(() => provider.Verify(tenant, Guid.NewGuid(), bill.Id, reply));
        Assert.Throws<ModuleException>(() => provider.Verify(tenant, company, Guid.NewGuid(), reply));
        Assert.Throws<ModuleException>(() => provider.Verify(tenant, company, bill.Id, reply with { Channel = "till" }));
        Assert.Throws<ModuleException>(() => provider.Verify(tenant, company, bill.Id, reply with { Amount = "1" }));
        Assert.Throws<ModuleException>(() => new TestPayments(false).Issue(tenant, company, bill.Id, view, input));
        Assert.Throws<ModuleException>(() => new TestPayments(false).Verify(tenant, company, bill.Id, reply));
    }
}
