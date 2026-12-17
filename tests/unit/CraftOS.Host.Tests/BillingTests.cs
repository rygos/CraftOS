using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly DateOnly Start = new(2028, 1, 31);
    private static readonly BillAddress Address = new("Dock 5", "24143", "Kiel", "DE");

    private static InvoiceTerms Plan()
    {
        var customer = Guid.NewGuid();
        var party = new BillParty(customer, 4, customer, 4, "K-1", "Beispiel", "business", Guid.NewGuid(), Address);
        var route = new InvoiceRoute(1, party, "b2b", "k@example.invalid", "K-1", null, "test-ubl",
            "Beleg", Actor, DateTime.UnixEpoch);
        var seller = new InvoiceSeller("Werft", Address, "DE123456789", "Kontakt", "+49 1234567",
            "w@example.invalid", "DE79000000001234567890");
        var rule = new InvoiceRule(1, Start, "A", seller, 1900, 30, true, true, "Freigabe", Actor, DateTime.UnixEpoch);
        var order = new BillableOrder(customer, Guid.NewGuid(), Guid.NewGuid(), "AU-1", "Instandhaltung", Guid.NewGuid(),
            1, Start, [new("Ventil", "3", "Stk", "C62", "10.50")], "10.50");
        return InvoiceRules.Terms(new(order, new(party, route, true)), rule, new(customer, order.OrderId,
            order.ContractId, 1, 1, Start, " Wartung ", null, 1, Start.AddMonths(3), false));
    }

    [Fact]
    public void LeapFebruaryPreservesTheAnchorAndTheEndIsInclusive()
    {
        var plan = Plan();
        Assert.Equal(Start, InvoiceRules.Next(plan, 0));
        Assert.Equal(new DateOnly(2028, 2, 29), InvoiceRules.Next(plan, 1));
        Assert.Equal(new DateOnly(2028, 3, 31), InvoiceRules.Next(plan, 2));
        Assert.Equal(new DateOnly(2028, 4, 30), InvoiceRules.Next(plan, 3));
        Assert.Null(InvoiceRules.Next(plan, 4));
        Assert.Null(InvoiceRules.Next(plan with { Months = 0 }, 0));
        Assert.Equal(new DateOnly(2029, 1, 31), InvoiceRules.Next(plan with { Months = 3, Until = null }, 4));
    }

    [Fact]
    public void BillingDayFollowsTheBerlinCalendarAcrossBothOffsets()
    {
        Assert.Equal(Start, InvoiceRules.Day(new(2028, 1, 30, 23, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2028, 6, 1), InvoiceRules.Day(new(2028, 5, 31, 22, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateOnly(2028, 5, 31), InvoiceRules.Day(new(2028, 5, 31, 21, 59, 59, DateTimeKind.Utc)));
    }

    [Fact]
    public void MoneyIsRoundedOncePerRateWithNoCultureDependentParsing()
    {
        Assert.Equal(new InvoiceTotals("10.50", "2.00", "12.50", "12.50", "19"), Plan().Totals);
        Assert.Equal("0.04", InvoiceRules.Totals("0.50", 700).Tax);
        foreach (var value in new[] { "0", "1.888", "27,00", "-1", "1e2", "1 000" })
            Assert.Throws<ModuleException>(() => InvoiceRules.Totals(value, 1900));
        Assert.Throws<ModuleException>(() => InvoiceRules.Totals("22", 1600));
    }

    [Theory]
    [InlineData("04011000-1234512345-06")]
    [InlineData("04011000-12345-03")]
    [InlineData("99-92")]
    [InlineData("04011000-aB42-15")]
    public void ValidRouteChecksumsAreNormalized(string code)
    {
        Assert.Equal(code.ToUpperInvariant(), InvoiceRules.LeitwegId(code));
    }

    [Theory]
    [InlineData("04011000-1234512345-16")]
    [InlineData("04011000--06")]
    [InlineData("0-55")]
    [InlineData("ÄB-99")]
    [InlineData("04011000-a/b-00")]
    [InlineData("04011000-12345-3")]
    public void RefuseIncompleteOrUnverifiablePublicRoutes(string code) =>
        Assert.Throws<ModuleException>(() => InvoiceRules.LeitwegId(code));

    [Fact]
    public void RejectBrokenIbanUnitsAndInvalidDocumentCharacters()
    {
        Assert.Equal("DE79000000001234567890", InvoiceRules.Iban("de79 0000 0000 1234 5678 90"));
        Assert.Throws<ModuleException>(() => InvoiceRules.Iban("DE79000000001234567891"));
        Assert.Throws<ModuleException>(() => InvoiceRules.Iban("DEZZ000000001234567890"));
        Assert.Equal("MTK", InvoiceRules.UnitCode("m²"));
        Assert.Equal("LS", InvoiceRules.UnitCode("PAU"));
        Assert.Equal("C62", InvoiceRules.UnitCode("Stk."));
        Assert.Throws<ModuleException>(() => InvoiceRules.UnitCode("Unbekannt"));
        Assert.Throws<ModuleException>(() => InvoiceRules.Text("Name\uffff", 14));
    }

    [Fact]
    public void APlanCommitsItsSourceAndPreventsClientSideRecipientSubstitution()
    {
        var plan = Plan();
        var source = new InvoiceInput(plan.Order, new(plan.Route.Party, plan.Route, true));
        var input = new InvoiceDraft(plan.Order.CustomerId, plan.Order.OrderId, plan.Order.ContractId,
            plan.Route.Revision, plan.Rule.Revision, Start, "Wartung", null, 1, plan.Until, false);
        InvoiceTerms Apply(InvoiceDraft draft) => InvoiceRules.Terms(source, plan.Rule, draft);
        Assert.Equal(plan, Apply(input));
        foreach (var change in new[] { input with { Months = -1 }, input with { Months = 0 },
                     input with { Until = Start.AddDays(-1) }, input with { RecipientRevision = 0 },
                     input with { RuleRevision = 2 }, input with { OrderId = Guid.NewGuid() } })
            Assert.Throws<ModuleException>(() => Apply(change));
        var changed = new RecipientCheck(plan.Route.Party with { Name = "Neu" }, plan.Route, true);
        Assert.Throws<ModuleException>(() => InvoiceRules.Terms(source with { Recipient = changed }, plan.Rule, input));
    }

    [Fact]
    public void AConfirmedEnvelopeIsNeverTransmittedAgain()
    {
        var transport = new TestMailbox(true);
        Assert.Equal("route_changed", transport.Outcome(false, false, 0));
        Assert.Equal("unavailable", transport.Outcome(true, false, 0));
        Assert.Equal("receipt_pending", transport.Outcome(true, false, 1));
        Assert.Equal("received", transport.Outcome(false, true, 2));
        Assert.Equal("received", new TestMailbox().Outcome(true, false, 0));
    }
}
