using System.Globalization;
using System.Text;
using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class PaymentRules
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static string Date(DateOnly day) => day.ToString("yyyy-MM-dd", Culture);
    public static string Eur(string value) =>
        Value(value).ToString("N2", CultureInfo.GetCultureInfo("de-DE")) + " EUR";

    public static PaymentPlan? Validate(PaymentPlan? plan, InvoiceTerms terms)
    {
        if (plan == null) return null;
        if (!CorrectionRules.Individual(terms) || terms.Correction?.Kind == "cancellation") throw Invalid();
        var amount = Value(terms.Totals.Payable);
        if (plan.Mode == "discount" && plan.Instalments == null && plan.DiscountBasisPoints is > 0 and < 10000 &&
            plan.DiscountDays is > 0 && plan.DiscountDays <= terms.Rule.PaymentDays)
        {
            var discount = Discount(amount, plan.DiscountBasisPoints.Value);
            return discount > 0 && discount < amount ? plan : throw Invalid();
        }
        if (plan.Mode != "instalments" || plan.DiscountBasisPoints != null || plan.DiscountDays != null ||
            plan.Instalments is not { Length: >= 2 and <= 24 } rates) throw Invalid();
        var prior = 0;
        var sum = 0m;
        var normalized = new List<PaymentPortion>();
        foreach (var rate in rates)
        {
            if (rate == null || rate.Days <= prior || rate.Days > 730) throw Invalid();
            var value = ProgressRules.PositiveAmount(rate.Amount);
            sum += value;
            normalized.Add(new(rate.Days, Money(value)));
            prior = rate.Days;
        }
        if (sum != amount) throw Invalid();
        return new("instalments", Instalments: normalized.ToArray());
    }

    public static DateOnly Due(InvoiceTerms terms, DateOnly issued) => issued.AddDays(
        terms.Plan?.Instalments?[^1].Days ?? terms.Rule.PaymentDays);

    public static string? StructuredTerms(InvoiceRecord document)
    {
        if (document.Terms.Plan is not { } plan) return null;
        if (plan.Mode == "discount")
            return "#SKONTO#TAGE=" + plan.DiscountDays!.Value.ToString(Culture) + "#PROZENT=" +
                Money(plan.DiscountBasisPoints!.Value / 100m) + "#\n";
        return string.Join(" · ", plan.Instalments!.Select((rate, index) =>
            "Rate " + (index + 1).ToString(Culture) + " bis " + Date(document.IssuedOn.AddDays(rate.Days)) +
            " " + Eur(rate.Amount)));
    }

    private static decimal Discount(decimal basis, int points) =>
        decimal.Round(basis * points / 10000m, 2, MidpointRounding.AwayFromZero);

    public static InvoiceClaim Claim(InvoiceRecord bill, PaymentPlan? plan, PaymentEvent[] history, DateOnly day)
    {
        var gross = Value(bill.Terms.Totals.Payable);
        var payments = history.Where(p => p.Kind == "receipt").ToArray();
        var paid = payments.Sum(p => Value(p.Amount!));
        var applied = payments.Sum(p => Value(p.Discount ?? "0"));
        var open = gross - paid - applied;
        if (open < 0 || applied != 0 && open != 0) throw Unavailable();
        PaymentDiscount? offer = null;
        if (plan?.DiscountDays is int days && plan.DiscountBasisPoints is int points)
        {
            var until = bill.IssuedOn.AddDays(days);
            var amount = Discount(gross, points);
            offer = new(until, points, Money(gross), Money(amount), Money(gross - amount), paid == 0 && day <= until);
        }
        var amounts = plan?.Instalments ?? [new PaymentPortion(bill.Terms.Rule.PaymentDays, Money(gross))];
        var remaining = paid + applied;
        var rates = new List<PaymentRate>();
        var overdue = 0m;
        foreach (var part in amounts)
        {
            var amount = Value(part.Amount);
            var used = Math.Min(amount, remaining);
            remaining -= used;
            var date = bill.IssuedOn.AddDays(part.Days);
            if (date < day) overdue += amount - used;
            rates.Add(new(rates.Count + 1, date, Money(amount), Money(used), Money(amount - used)));
        }
        var due = rates.FirstOrDefault(rate => Value(rate.Open) > 0);
        var payNow = offer?.Available == true ? offer.Discounted :
            overdue > 0 ? Money(overdue) : due?.Open ?? "0.00";
        return new(due?.DueOn ?? rates[^1].DueOn, Money(gross), Money(paid), Money(applied), Money(open),
            payNow, Money(overdue), offer, rates.ToArray());
    }

    public static string? Allowance(InvoiceClaim claim, string payment, DateOnly paidOn)
    {
        if (Value(payment) > Value(claim.Open)) throw Conflict();
        var offer = claim.Discount;
        return offer != null && claim.Paid == "0.00" && paidOn <= offer.Until && payment == offer.Discounted
            ? offer.Amount : null;
    }

    public static CollectionSchedule Schedule(CollectionSchedule? schedule)
    {
        if (schedule == null || schedule.ReminderAfter < 1 || schedule.FirstAfter <= schedule.ReminderAfter ||
            schedule.SecondAfter <= schedule.FirstAfter || schedule.SecondAfter > 365) throw Invalid();
        return schedule;
    }

    public static BankTransfer Transfer(InvoiceRecord invoice, string amount)
    {
        var account = invoice.Terms.Rule.Seller;
        BankTransfer Error(string code) => new(account.Name, account.Iban, invoice.Number, amount, code, null);
        string iban;
        try { iban = Iban(account.Iban); }
        catch (Context.ModuleException) { return Error("iban"); }
        if (Value(amount) is < 0.01m or > 999999999.99m) return Error("amount");
        if (string.IsNullOrWhiteSpace(account.Name) || account.Name.Length > 70 || account.Name.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(invoice.Number) || invoice.Number.Length > 140 || invoice.Number.Any(char.IsControl))
            return Error("fields");
        // EPC069-12 version 002, UTF-8. German SEPA account, no BIC. Only the unstructured reference is set.
        var payload = string.Join('\n', "BCD", "002", "1", "SCT", "", account.Name, iban, "EUR" + amount,
            "", "", invoice.Number);
        // Leave room for the explicit UTF-8 ECI header in a version 13, medium-error-correction symbol.
        return Encoding.UTF8.GetByteCount(payload) > 330 ? Error("fields") :
            new(account.Name, iban, invoice.Number, amount, null, payload);
    }
}
