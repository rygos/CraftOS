using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static InvoiceTerms Taxable(string regime = "regular", bool consumer = false)
    {
        var single = Single();
        var versions = single.Rule with { Policy = new(Start.AddYears(1), "Referenz 2028", regime, false),
            TaxBasisPoints = regime == "small" ? 0 : 1900 };
        var route = consumer ? single.Route with { Kind = "b2c", Party = single.Route.Party with { Kind = "private" } } : single.Route;
        var order = single.Order with { Net = "110.56", Lines = [
            new("Leistung", "1", "Std", "HUR", "10.50"),
            new("Material", "1", "Stk", "C62", "100.00"),
            new("A", "1", "Stk", "C62", "0.03"), new("B", "1", "Stk", "C62", "0.03")] };
        return single with { Rule = versions, Route = route, Order = order, Totals = InvoiceRules.Totals(order.Net, 1900) };
    }

    private static TaxDraft Choice(string mode, int rate = 0) => new(mode,
        Enumerable.Range(1, 4).Select(n => new TaxSelection(n, rate, "other")).ToArray(), "Abgleich Muster", true);
    private static InvoiceTerms Assess(InvoiceTerms source, TaxDraft? assessment) =>
        InvoiceTax.Assess(source, assessment, Actor, DateTime.UnixEpoch);

    [Fact]
    public void SeparateTaxGroupsRoundOncePerRateAndRestrictLaborToMarkedRows()
    {
        var data = Choice("regular", 700) with
        {
            Lines = [new(1, 1900, "labor"), new(2, 700, "material"), new(3, 1900, "other"), new(4, 1900, "other")]
        };
        var result = Assess(Taxable(consumer: true), data);
        Assert.Equal(new InvoiceTotals("110.56", "9.01", "119.57", "119.57", "mixed"), result.Totals);
        Assert.Equal(new TaxGroup("S", "7", "100.00", "7.00", null), result.Tax!.Groups[0]);
        Assert.Equal(new TaxGroup("S", "19", "10.56", "2.01", null), result.Tax.Groups[1]);
        var labor = Assert.IsType<LaborCosts>(result.Tax.Labor);
        Assert.Equal("10.50", labor.Net);
        Assert.Equal("2.00", labor.Tax);
        Assert.Equal("12.50", labor.Gross);
        Assert.Equal(1, Assert.Single(labor.Positions));
        Assert.Equal(Actor, result.Tax.CheckedBy);
        Assert.Null(Assess(Taxable(consumer: true), Choice("regular", 1900)).Tax!.Labor);
        Assert.Throws<ModuleException>(() => Assess(Taxable(), data));
        Assert.Throws<ModuleException>(() => Assess(Taxable(consumer: true), data with { Lines = data.Lines.Reverse().ToArray() }));
    }

    [Fact]
    public void ExemptionHasALegalBasisAndCannotLeaveItsTaxableRateOrReverseEvidenceInPlace()
    {
        var terms = Taxable();
        var draft = Choice("exempt") with { Exemption = "§ 4 Nr. 12 Buchst. a UStG" };
        var group = Assert.Single(Assess(terms, draft).Tax!.Groups);
        Assert.Equal("E", group.Category);
        Assert.Equal("0.00", group.Tax);
        Assert.Contains("§ 4", group.LegalText);
        var invalid = new[] { Choice("exempt"), draft with { Exemption = "§ 19 UStG" },
            draft with { Exemption = "§4 Nr. 12 UStG und § 13b UStG" }, draft with { Exemption = "Keine Steuer" },
            draft with { Exemption = " " }, draft with { Reason = "" },
            draft with { Confirmed = false }, draft with { Lines = Choice("regular", 1900).Lines },
            draft with { Mode = "regular" }, draft with { Mode = "unmapped" }, draft with { Lines = [] },
            draft with { Reverse = new("DE123456788", "Referenz", Start, Start, true) } };
        foreach (var choice in invalid) Assert.Throws<ModuleException>(() => Assess(terms, choice));
        Assert.Throws<ModuleException>(() => Assess(terms, Choice("regular", 0)));
        Assert.Throws<ModuleException>(() => Assess(terms, Choice("regular", 1600)));
    }

    [Fact]
    public void SmallBusinessIsBoundToTheCompanyPolicyAndCannotBeChosenAsADiscount()
    {
        var terms = Taxable("small");
        var data = Assess(terms, Choice("small"));
        Assert.Equal(data.Totals.Net, data.Totals.Gross);
        Assert.Equal("0.00", data.Totals.Tax);
        Assert.Equal(InvoiceTax.SmallText, Assert.Single(data.Tax!.Groups).LegalText);
        Assert.Throws<ModuleException>(() => Assess(terms, null));
        Assert.Throws<ModuleException>(() => Assess(terms, Choice("regular", 700)));
        Assert.Throws<ModuleException>(() => Assess(Taxable(), Choice("small")));
        Assert.Throws<ModuleException>(() => Assess(Single(), Choice("small")));
        Assert.Throws<ModuleException>(() => InvoiceTax.ForPeriod(data, Taxable().Rule, Start.AddDays(1)));
    }

    [Theory]
    [InlineData("construction", "Nr. 4")]
    [InlineData("cleaning", "Nr. 8")]
    public void ReverseChargeRequiresACheckedBuyerAndEvidenceOnTheServiceDate(string mode, string paragraph)
    {
        var terms = Taxable();
        var proof = new ReverseProof("de991111111", "Abschnitt 2", Start, Start.AddYears(3).AddDays(-1), true);
        var draft = Choice(mode) with { Reverse = proof };
        var result = Assess(terms, draft);
        var group = Assert.Single(result.Tax!.Groups);
        Assert.Equal("AE", group.Category);
        Assert.Equal("0.00", group.Tax);
        Assert.Contains(InvoiceTax.ReverseText, group.LegalText);
        Assert.Contains(paragraph, group.LegalText);
        Assert.Equal("DE991111111", result.Tax.Selection.Reverse!.VatId);
        Assert.Throws<ModuleException>(() => Assess(Taxable(consumer: true), draft));
        Assert.Throws<ModuleException>(() => Assess(terms, draft with { Reverse = null }));
        foreach (var bad in new[] { proof with { RecipientChecked = false }, proof with { From = Start.AddDays(1) },
            proof with { Through = Start.AddYears(3) }, proof with { Through = Start.AddDays(-1) },
            proof with { VatId = terms.Rule.Seller.VatId }, proof with { Certificate = "" }, proof with { VatId = "AT" } })
            Assert.Throws<ModuleException>(() => Assess(terms, draft with { Reverse = bad }));
    }

    [Fact]
    public void ExemptAdvancesNeverIntroduceAnImplicitTaxFromTheCompanyDefault()
    {
        var selection = new TaxDraft("exempt", [new(1, 0, "other")], "Musterfall", true, "§ 4 Nr. 12 UStG");
        var data = Taxable();
        var terms = data with { Totals = InvoiceTax.Preliminary(data.Order.Net, data.Rule, selection) };
        var first = Original(Assess(Stage(terms, "advance", "40.00", ProgressRules.Account([], [])), selection));
        var paid = ProgressRules.Account([first], [Paid(first, "35.25")]);
        var final = Assess(Stage(terms, "final", null, paid), selection);
        Assert.Equal("35.25", final.Settlement!.CreditNet);
        Assert.Equal("0.00", final.Settlement.CreditTax);
        Assert.Equal("75.31", final.Totals.Payable);
        Assert.Equal("E", Assert.Single(final.Tax!.Groups).Category);
        Assert.Throws<ModuleException>(() => Assess(final, selection with { Lines = [new(1, 0, "labor")] }));
        Assert.Throws<ModuleException>(() => Stage(data, "final", null, paid));
    }

    [Fact]
    public void DatedPolicyEndsInclusivelyAndOnlyAnExplicitCorrectionCanReplaceIt()
    {
        var source = Taxable();
        var first = source.Rule;
        var through = first.Policy!.Through;
        var next = first with { Effective = through.AddDays(1), Revision = 2, Version = "B",
            Policy = first.Policy with { Through = through.AddYears(1), RequireOrderReference = true } };
        InvoiceTax.CheckWindow(next, [first]);
        InvoiceTax.CheckDate(first, through);
        InvoiceTax.CheckDate(next, through.AddDays(1));
        Assert.Throws<ModuleException>(() => InvoiceTax.CheckDate(first, through.AddDays(1)));
        Assert.Throws<ModuleException>(() => InvoiceTax.CheckWindow(next with { Effective = through }, [first]));
        Assert.Throws<ModuleException>(() => InvoiceTax.CheckWindow(next with { Policy = null }, [first]));
        var fixedRule = first with { Revision = 3, Version = "A2", Policy = first.Policy with { ReplacesRevision = 1 } };
        InvoiceTax.CheckWindow(fixedRule, [first, next]);
        Assert.Throws<ModuleException>(() => InvoiceTax.CheckWindow(fixedRule with { Revision = 4, Version = "A3" },
            [first, next, fixedRule]));
        Assert.Throws<ModuleException>(() => InvoiceTax.ForPeriod(source, next, through.AddDays(1)));
        Assert.Equal(2, InvoiceTax.ForPeriod(source with { OrderReference = "Ord-98" }, next,
            through.AddDays(1)).Rule.Revision);
        Assert.Equal(1, first.Revision);
    }
}
