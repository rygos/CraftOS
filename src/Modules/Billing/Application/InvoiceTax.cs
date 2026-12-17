using System.Globalization;
using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class InvoiceTax
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public const string ReverseText = "Steuerschuldnerschaft des Leistungsempfängers";
    public const string SmallText = "Steuerbefreiung für Kleinunternehmer nach § 19 UStG.";

    public static TaxWindow? Policy(SetInvoiceRule input)
    {
        if (input.Policy is not { } policy)
        {
            if (input.TaxBasisPoints is not (700 or 1900)) throw Invalid();
            return null;
        }
        if (policy.Through < input.Effective || policy.Through.Year > 2199 || policy.ReplacesRevision is <= 0 ||
            policy.Regime is not ("regular" or "small") ||
            (policy.Regime == "small" ? input.TaxBasisPoints != 0 : input.TaxBasisPoints is not (700 or 1900)))
            throw Invalid();
        return policy with { Source = Text(policy.Source, 300) };
    }

    public static void CheckWindow(InvoiceRule candidate, InvoiceRule[] existing)
    {
        if (candidate.Policy is not { } window)
        {
            if (existing.Any(r => r.Policy != null)) throw Conflict();
            return;
        }
        if (existing.Any(r => string.Equals(candidate.Version, r.Version, StringComparison.OrdinalIgnoreCase)))
            throw Conflict();
        var replaced = existing.Select(r => r.Policy?.ReplacesRevision).OfType<long>().ToHashSet();
        var overlaps = existing.Where(r => !replaced.Contains(r.Revision) && r.Policy != null &&
            r.Effective <= window.Through && candidate.Effective <= r.Policy.Through).ToArray();
        if (window.ReplacesRevision is long reference)
        {
            if (overlaps.Length != 1 || overlaps[0].Revision != reference || overlaps[0].Effective != candidate.Effective ||
                overlaps[0].Policy!.Through != window.Through) throw Conflict();
        }
        else if (overlaps.Length > 0) throw Conflict();
        // An older rule with an implicit end must never take over inside or after a dated policy.
        if (existing.Any(r => r.Policy == null && r.Effective > candidate.Effective)) throw Conflict();
    }

    public static void CheckDate(InvoiceRule rule, DateOnly serviceDate)
    {
        if (rule.Effective > serviceDate || rule.Policy?.Through < serviceDate) throw Conflict();
    }

    public static InvoiceTotals Preliminary(string net, InvoiceRule rule, TaxDraft? draft)
    {
        if (rule.Policy?.Regime == "small" && draft?.Mode != "small") throw Invalid();
        if (draft != null && rule.Policy == null) throw Conflict();
        if (draft?.Mode is "small" or "exempt" or "construction" or "cleaning")
        {
            var value = Value(net);
            if (value is <= 0 or > 9999999999999999m || decimal.Round(value, 2) != value) throw Invalid();
            var normalized = Money(value);
            return new(normalized, "0.00", normalized, normalized, "0");
        }
        return Totals(net, rule.TaxBasisPoints);
    }

    private static ReverseProof VerifyReverse(InvoiceTerms terms, ReverseProof? proof)
    {
        if (proof == null || !proof.RecipientChecked || terms.Route.Kind != "b2b" ||
            terms.Route.Party.Kind != "business" || terms.Route.Party.RecipientId != terms.Order.CustomerId ||
            proof.From.Year is < 2000 or > 2199 || proof.Through.Year > 2199 ||
            proof.From > terms.ServiceDate || proof.Through < terms.ServiceDate ||
            proof.Through >= proof.From.AddYears(3)) throw Invalid();
        var vatId = Text(proof.VatId, 11).ToUpperInvariant();
        if (vatId.Length != 11 || !vatId.StartsWith("DE", StringComparison.Ordinal) ||
            !vatId[2..].All(char.IsAsciiDigit) || vatId == terms.Rule.Seller.VatId) throw Invalid();
        return proof with { VatId = vatId, Certificate = Text(proof.Certificate, 100) };
    }

    private static string Exemption(string? value)
    {
        var text = Text(value, 180);
        var key = string.Concat(text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        var prefix = key.StartsWith("§4NR.", StringComparison.Ordinal) ? "§4NR." : "§4NUMMER";
        if (!key.StartsWith(prefix, StringComparison.Ordinal) || key.Length <= prefix.Length ||
            !char.IsAsciiDigit(key[prefix.Length]) || !key.Contains("USTG", StringComparison.Ordinal) ||
            key.Count(c => c == '§') != 1) throw Invalid();
        return text;
    }

    private static string? LegalText(TaxDraft draft) => draft.Mode switch
    {
        "regular" => null,
        "small" => SmallText,
        "exempt" => "Steuerbefreit gemäß " + Exemption(draft.Exemption),
        "construction" => ReverseText + " · Bauleistungen nach § 13b Abs. 2 Nr. 4 und Abs. 5 UStG.",
        "cleaning" => ReverseText + " · Gebäudereinigung nach § 13b Abs. 2 Nr. 8 und Abs. 5 UStG.",
        _ => throw Invalid()
    };

    private static decimal Tax(decimal net, int bp) =>
        decimal.Round(net * bp / 10000m, 2, MidpointRounding.AwayFromZero);

    public static InvoiceTerms Assess(InvoiceTerms terms, TaxDraft? draft, Guid actor, DateTime at)
    {
        var policy = terms.Rule.Policy;
        CheckDate(terms.Rule, terms.ServiceDate);
        if (policy?.RequireOrderReference == true && terms.Route.Kind != "b2c" && terms.OrderReference == null)
            throw Invalid();
        if (draft == null)
        {
            if (policy?.Regime == "small") throw Invalid();
            return terms;
        }
        var reverse = draft.Mode is "construction" or "cleaning";
        if (policy == null || !draft.Confirmed || draft.Lines == null ||
            (policy.Regime == "small") != (draft.Mode == "small") ||
            reverse != (draft.Reverse != null) || (draft.Mode == "exempt") != (draft.Exemption != null))
            throw Invalid();
        var legal = LegalText(draft);
        var evidence = reverse ? VerifyReverse(terms, draft.Reverse) : null;
        var normalized = draft with { Reason = Text(draft.Reason, 300), Reverse = evidence,
            Exemption = draft.Exemption?.Trim() };
        var lines = ProgressRules.Lines(terms);
        if (lines.Length != draft.Lines.Length || lines.Length == 0) throw Invalid();
        var work = new List<int>();
        for (var index = 0; index < lines.Length; index++)
        {
            var entry = draft.Lines[index];
            if (entry == null || entry.Position != index + 1 || entry.Cost is not ("other" or "labor" or "material") ||
                (draft.Mode == "regular" ? entry.BasisPoints is not (700 or 1900) : entry.BasisPoints != 0))
                throw Invalid();
            if (terms.Settlement != null && (entry.Cost != "other" ||
                draft.Mode == "regular" && entry.BasisPoints != terms.Rule.TaxBasisPoints)) throw Invalid();
            if (entry.Cost == "labor")
            {
                if (terms.Route.Kind != "b2c" || terms.Route.Party.Kind != "private") throw Invalid();
                work.Add(entry.Position);
            }
        }
        var category = draft.Mode == "regular" ? "S" : reverse ? "AE" : "E";
        decimal workNet = 0, workTax = 0;
        var groups = new List<TaxGroup>();
        foreach (var group in draft.Lines.GroupBy(line => line.BasisPoints).OrderBy(g => g.Key))
        {
            var net = group.Sum(line => Value(lines[line.Position - 1].Net));
            var labor = group.Where(line => line.Cost == "labor").Sum(line => Value(lines[line.Position - 1].Net));
            workNet += labor;
            workTax += Tax(labor, group.Key);
            groups.Add(new(category, (group.Key / 100m).ToString(Culture), Money(net), Money(Tax(net, group.Key)), legal));
        }
        var total = groups.Sum(group => Value(group.Net));
        if (total != Value(terms.Totals.Net)) throw Conflict();
        var tax = groups.Sum(group => Value(group.Tax));
        var credit = terms.Settlement == null ? 0 : Value(terms.Settlement.CreditGross);
        var totals = new InvoiceTotals(Money(total), Money(tax), Money(total + tax), Money(total + tax - credit),
            groups.Count == 1 ? groups[0].Rate : "mixed");
        if (terms.Settlement != null && totals != terms.Totals) throw Conflict();
        var costs = work.Count == 0 ? null : new LaborCosts(Money(workNet), Money(workTax), Money(workNet + workTax),
            work.ToArray());
        return terms with { Totals = totals, Tax = new(normalized, groups.ToArray(), costs, actor, at) };
    }

    public static InvoiceTerms ForPeriod(InvoiceTerms previous, InvoiceRule rule, DateOnly date)
    {
        var tax = previous.Tax;
        var fresh = previous with { Rule = rule, ServiceDate = date, Tax = null,
            Totals = Preliminary(previous.Order.Net, rule, tax?.Selection) };
        return Assess(fresh, tax?.Selection, tax?.CheckedBy ?? Guid.Empty, tax?.CheckedAt ?? default);
    }
}
