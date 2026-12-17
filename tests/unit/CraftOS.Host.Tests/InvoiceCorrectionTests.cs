using CraftOS.Billing;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Xunit;

namespace CraftOS.Host.Tests;

public sealed partial class BillingTests
{
    private static InvoiceEvidence Proof(InvoiceRecord record) =>
        new(record, "ubl", InvoiceRules.Digest(record), [], null);

    [Fact]
    public void CancellationUsesTheOriginalLinesAndReplacementRecomputesMixedTaxAndLabor()
    {
        var selection = Choice("regular", 700) with
        {
            Lines = [new(1, 1900, "labor"), new(2, 700, "material"), new(3, 1900, "other"), new(4, 1900, "other")]
        };
        var first = Proof(Original(Assess(Taxable(consumer: true), selection)));
        var cancellation = CorrectionRules.Cancel(first.Document, first.Digest, 2);
        var credit = Proof(Original(cancellation, 3) with { FileId = first.Document.FileId });
        Assert.Equal(first.Document.Terms.Totals, cancellation.Totals);
        Assert.Equal("0.00", CorrectionRules.Account([credit, first])!.Gross);
        var corrected = CorrectionRules.Replace(credit.Document, credit.Digest, 4,
            ["9.50", "90.00", "0.03", "0.03"], Actor, DateTime.UnixEpoch);
        Assert.Equal(first.Document.Terms.Order, corrected.Order);
        Assert.Equal("9.50", ProgressRules.Lines(corrected)[0].Net);
        Assert.Equal("10.50", first.Document.Terms.Order.Lines[0].Net);
        Assert.Equal("11.31", corrected.Tax!.Labor!.Gross);
        Assert.Equal(new InvoiceTotals("99.56", "8.12", "107.68", "107.68", "mixed"), corrected.Totals);
        var last = Proof(Original(corrected, 5) with { FileId = first.Document.FileId });
        var account = CorrectionRules.Account([last, credit, first])!;
        Assert.Equal(last.Document.Id, account.ActiveId);
        Assert.Equal(["119.57", "0.00", "107.68"], account.Entries.Select(row => row.RunningGross));
        Assert.Equal(credit.Document.Number, last.Document.Terms.Correction!.Cancellation!.Number);
        Assert.Equal(4, last.Document.Terms.Correction.PreparedRevision);
    }

    [Fact]
    public void ACorrectedInvoiceCanBeReversedWithoutRevertingToTheOrderedAmount()
    {
        var first = Proof(Original(Single()));
        var credit = Proof(Original(CorrectionRules.Cancel(first.Document, first.Digest, 2), 3));
        var replaced = CorrectionRules.Replace(credit.Document, credit.Digest, 4, ["9.50"], Actor, DateTime.UnixEpoch);
        var next = Proof(Original(replaced, 5));
        var reversed = CorrectionRules.Cancel(next.Document, next.Digest, 6);
        Assert.Equal("9.50", Assert.Single(ProgressRules.Lines(reversed)).Net);
        Assert.Equal("11.31", reversed.Totals.Gross);
        Assert.Equal(next.Document.Id, reversed.Correction!.Source.Id);
        Assert.Null(reversed.Correction.Cancellation);
    }

    [Fact]
    public void MissingChangedAndDuplicateLinksCannotCreateAFictitiousBalance()
    {
        var first = Proof(Original(Single()));
        var terms = CorrectionRules.Cancel(first.Document, first.Digest, 2);
        var credit = Proof(Original(terms, 3) with { FileId = first.Document.FileId });
        var wrong = Proof(credit.Document with { Terms = terms with { Totals = InvoiceRules.Totals("9.00", 1900) } });
        Assert.Throws<ModuleException>(() => CorrectionRules.Account([credit]));
        Assert.Throws<ModuleException>(() => CorrectionRules.Account([credit, credit, first]));
        Assert.Throws<ModuleException>(() => CorrectionRules.Account([credit, first with { Digest = "different" }]));
        Assert.Throws<ModuleException>(() => CorrectionRules.Account([wrong, first]));
        Assert.Throws<ModuleException>(() => CorrectionRules.Cancel(credit.Document, credit.Digest, 4));
        Assert.Throws<ModuleException>(() => CorrectionRules.Cancel(Original(Plan()), "sample", 2));
        Assert.Throws<ModuleException>(() => CorrectionRules.Cancel(Original(
            Stage(Single(), "advance", "4", ProgressRules.Account([], []))), "sample", 2));
    }

    [Theory]
    [InlineData("10.5")]
    [InlineData("0")]
    [InlineData("1.234")]
    [InlineData("10000000000000000.00")]
    [InlineData("1E1")]
    public void AReplacementMustContainADifferentPositiveAmountInCents(string value)
    {
        var credit = Original(CorrectionRules.Cancel(Original(Single()), "source", 2), 3);
        Assert.Throws<ModuleException>(() => CorrectionRules.Replace(credit, "credit", 4, [value], Actor, DateTime.UnixEpoch));
    }
}
