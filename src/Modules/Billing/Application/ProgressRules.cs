using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class ProgressRules
{
    public static string Label(string kind) => kind switch
    {
        "advance" => "Anzahlungsrechnung",
        "instalment" => "Abschlagsrechnung",
        "partial" => "Teilrechnung",
        "final" => "Schlussrechnung",
        _ => throw Invalid()
    };

    public static InvoiceLine[] Lines(InvoiceTerms terms) =>
        terms.Settlement is not { } stage ? terms.Correction?.Lines ?? terms.Order.Lines :
            [new(stage.Description, "1", "Pauschale", "LS", terms.Totals.Net)];

    public static IEnumerable<string> Statement(InvoiceTerms terms)
    {
        if (terms.Settlement is not { } stage) yield break;
        var culture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        string Eur(string value) => Value(value).ToString("N2", culture) + " EUR";
        yield return Label(stage.Kind) + " · Auftrag netto " + Eur(terms.Order.Net);
        yield return stage.Kind == "advance" ?
            "Vorauszahlung für eine noch auszuführende Leistung. Geplant für " + terms.ServiceDate.ToString("d", culture) + "." :
            "Leistungsstand gesamt netto " + Eur(stage.CumulativeNet) +
                " · davon bereits getrennt abgerechnet " + Eur(stage.ClosedNet);
        foreach (var item in stage.Previous)
        {
            yield return item.Number + " vom " + item.IssuedOn.ToString("d", culture) + " · " + Label(item.Kind) +
                " · bezahlt " + Eur(item.PaidGross) + " (netto " + Eur(item.PaidNet) + ", Steuer " + Eur(item.PaidTax) + ")" +
                (item.Kind == "partial" ? " · separat offen " + Eur(item.OpenGross) : " · durch Folgestand abgelöst");
        }
        if (stage.Previous.Length > 0)
        {
            yield return "Hier angerechnet " + Eur(stage.CreditNet) + " netto + " + Eur(stage.CreditTax) +
                " Steuer = " + Eur(stage.CreditGross) + " brutto.";
            yield return "Zahlungen auf den Auftrag " + Eur(stage.PaidGross) +
                " · aus Teilrechnungen gesondert offen " + Eur(stage.SeparateOpenGross) + ".";
        }
    }

    public static decimal PositiveAmount(string? input)
    {
        var text = Text(input, 20);
        var parts = text.Split('.');
        if (parts.Length > 2 || parts[0].Length is 0 or > 17 ||
            parts.Length == 2 && parts[1].Length is 0 or > 2 || parts.Any(part => !part.All(char.IsAsciiDigit)))
            throw Invalid();
        var value = Value(text);
        return value > 0 ? value : throw Invalid();
    }

    public static string Reference(string? input)
    {
        var number = Text(input, 80).ToUpperInvariant();
        if (!char.IsAsciiLetterOrDigit(number[0]) ||
            number.Any(c => !char.IsAsciiLetterOrDigit(c) && !"./_-".Contains(c))) throw Invalid();
        return number;
    }

    // Only the active cumulative claim remains collectible. Completed partial services are independent.
    public static ProgressAccount Account(InvoiceRecord[] issued, InvoicePayment[] receipts)
    {
        if (issued.Select(r => r.Id).Distinct().Count() != issued.Length ||
            receipts.Select(r => r.Id).Distinct().Count() != receipts.Length ||
            receipts.Any(p => !issued.Any(r => r.Id == p.InvoiceId))) throw Conflict();
        var paid = receipts.ToLookup(p => p.InvoiceId);
        var items = new List<ProgressItem>();
        foreach (var invoice in issued)
        {
            var terms = invoice.Terms;
            var stage = terms.Settlement ?? throw Conflict();
            var totals = terms.Totals;
            var gross = paid[invoice.Id].Sum(p => Value(p.Amount));
            var due = Value(totals.Payable);
            if (gross > due) throw Conflict();
            // The final cent follows the actual tax split on the document, including prior credits.
            var remainingNet = Value(totals.Net) - Value(stage.CreditNet);
            var remainingTax = Value(totals.Tax) - Value(stage.CreditTax);
            var net = totals.Rate == "0" ? gross : decimal.Round(gross * 10000m / (10000m + terms.Rule.TaxBasisPoints), 2,
                MidpointRounding.AwayFromZero);
            net = Math.Clamp(net, Math.Max(0, gross - remainingTax), Math.Min(gross, remainingNet));
            var replaced = stage.Kind is "advance" or "instalment" && invoice.Id != issued[^1].Id;
            items.Add(new(invoice.Id, stage.Kind, invoice.Number, invoice.IssuedOn, terms.ServiceDate,
                stage.CumulativeNet, totals, Money(net), Money(gross - net), Money(gross),
                Money(replaced ? 0 : due - gross), replaced));
        }
        var boundary = items.FindLastIndex(i => i.Kind == "partial");
        var credit = items.Skip(boundary + 1).Where(i => i.Kind is "advance" or "instalment").Sum(i => Value(i.PaidGross));
        var digest = items.Count == 0 ? null : Digest(new { items, receipts });
        return new(digest, items.ToArray(), receipts, Money(items.Sum(i => Value(i.PaidGross))),
            Money(items.Sum(i => Value(i.OpenGross))), boundary < 0 ? "0.00" : items[boundary].CumulativeNet,
            Money(credit), Money(items.Where(i => i.Kind == "partial").Sum(i => Value(i.OpenGross))));
    }

    public static InvoiceTerms Settle(InvoiceTerms terms, ProgressDraft draft, ProgressAccount account)
    {
        if (!draft.Confirmed || terms.Months != 0 || draft.PreviousIds == null ||
            draft.Kind is not ("advance" or "instalment" or "partial" or "final")) throw Invalid();
        var prior = account.Items;
        if (draft.BalanceDigest != account.Digest || !draft.PreviousIds.SequenceEqual(prior.Select(r => r.Id)))
            throw Conflict();
        var last = prior.LastOrDefault();
        if (last?.Kind == "final" || draft.Kind == "advance" && last != null ||
            draft.Kind == "final" && last == null) throw Conflict();
        var order = Value(terms.Order.Net);
        var closed = Value(account.ClosedNet);
        if (draft.Kind == "final" && draft.CumulativeNet != null) throw Invalid();
        var cumulative = draft.Kind == "final" ? order : PositiveAmount(draft.CumulativeNet);
        if (cumulative > order || cumulative <= closed || draft.Kind == "partial" && cumulative == order) throw Invalid();
        if (last is { Kind: not "advance" } && (terms.ServiceDate < last.ServiceDate ||
            cumulative < Value(last.CumulativeNet) ||
            draft.Kind == "instalment" && cumulative == Value(last.CumulativeNet))) throw Conflict();

        var openSection = prior.Skip(Array.FindLastIndex(prior, i => i.Kind == "partial") + 1).ToArray();
        if (openSection.Any(i => i.Totals.Rate != terms.Totals.Rate)) throw Conflict();
        var creditNet = openSection.Sum(i => Value(i.PaidNet));
        var creditTax = openSection.Sum(i => Value(i.PaidTax));
        var credit = Value(account.CreditGross);
        var net = Money(cumulative - closed);
        var totals = terms.Totals.Rate == "0" ? new InvoiceTotals(net, "0.00", net, net, "0") :
            Totals(net, terms.Rule.TaxBasisPoints);
        var payable = Value(totals.Gross) - credit;
        if (payable < 0 || creditNet > Value(totals.Net) || creditTax > Value(totals.Tax) ||
            creditNet + creditTax != credit) throw Conflict();
        var stage = new InvoiceSettlement(draft.Kind, Text(draft.Description, 300), Money(cumulative), account.ClosedNet,
            Money(creditNet), Money(creditTax), account.CreditGross, account.PaidGross, account.SeparateOpenGross,
            Money(payable + Value(account.SeparateOpenGross)), prior, account.Digest);
        return terms with { Settlement = stage, Totals = totals with { Payable = Money(payable) } };
    }
}
