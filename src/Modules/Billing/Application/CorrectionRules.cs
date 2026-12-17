using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class CorrectionRules
{
    public static bool Individual(InvoiceTerms terms) => terms.Months == 0 && terms.Settlement == null;

    public static DocumentLink Link(InvoiceRecord document, string digest) =>
        new(document.Id, document.Number, document.IssuedOn, digest);

    public static InvoiceTerms Cancel(InvoiceRecord original, string digest, long revision)
    {
        var terms = original.Terms;
        if (!Individual(terms) || terms.Correction?.Kind == "cancellation") throw Conflict();
        return terms with { Plan = null, Correction = new("cancellation", revision, Link(original, digest), null, ProgressRules.Lines(terms)) };
    }

    public static InvoiceTerms Replace(InvoiceRecord credit, string digest, long revision, string[]? amounts,
        Guid actor, DateTime at)
    {
        var terms = credit.Terms;
        if (!Individual(terms) || terms.Correction is not { Kind: "cancellation" } cancelled) throw Conflict();
        if (amounts == null || amounts.Length != cancelled.Lines.Length) throw Invalid();
        var lines = cancelled.Lines.Select((line, i) =>
            line with { Net = Money(ProgressRules.PositiveAmount(amounts[i])) }).ToArray();
        if (lines.Select(l => Value(l.Net)).SequenceEqual(cancelled.Lines.Select(l => Value(l.Net)))) throw Invalid();
        var amount = Money(lines.Sum(l => Value(l.Net)));
        var selection = terms.Tax?.Selection;
        var replacement = terms with
        {
            Correction = new("replacement", revision, cancelled.Source, Link(credit, digest), lines),
            Totals = InvoiceTax.Preliminary(amount, terms.Rule, selection),
            Tax = null
        };
        return InvoiceTax.Assess(replacement, selection, actor, at);
    }

    // Only issued documents affect the receivable. A credit carries positive UBL amounts and reverses the sign here.
    public static CorrectionAccount? Account(InvoiceEvidence[] newestFirst)
    {
        if (newestFirst.Length == 0 || !Individual(newestFirst[0].Document.Terms)) return null;
        var entries = new List<AdjustmentEntry>();
        decimal net = 0, tax = 0, gross = 0;
        DocumentLink? active = null, cancelled = null, reversal = null;
        foreach (var item in newestFirst.Reverse())
        {
            var record = item.Document;
            var terms = record.Terms;
            var change = terms.Correction;
            var link = Link(record, item.Digest);
            var totals = terms.Totals;
            var sign = 1;
            switch (change?.Kind)
            {
                case null when entries.Count == 0:
                    active = link;
                    break;
                case "cancellation" when active == change.Source && active != null:
                    cancelled = active;
                    active = null;
                    reversal = link;
                    sign = -1;
                    break;
                case "replacement" when active == null && cancelled == change.Source &&
                    reversal != null && reversal == change.Cancellation:
                    active = link;
                    break;
                default: throw Unavailable();
            }
            var lineNet = sign * Value(totals.Net);
            var lineTax = sign * Value(totals.Tax);
            var lineGross = sign * Value(totals.Gross);
            net += lineNet;
            tax += lineTax;
            gross += lineGross;
            if (net + tax != gross || active == null && (net != 0 || tax != 0 || gross != 0)) throw Unavailable();
            entries.Add(new(record.Id, record.Number, record.IssuedOn, change?.Kind ?? "standard", change?.Source.Number,
                Money(lineNet), Money(lineTax), Money(lineGross), Money(gross)));
        }
        return new(entries.ToArray(), Money(net), Money(tax), Money(gross), active?.Id);
    }
}
