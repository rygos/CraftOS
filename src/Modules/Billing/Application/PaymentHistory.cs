using CraftOS.Billing.Contracts.V1;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing;

public static class PaymentHistory
{
    public static PaymentEvent? Pending(PaymentEvent[] history)
    {
        var latest = history.LastOrDefault(e => e.Kind is "intent" or "declined" or "receipt");
        return latest?.Kind == "intent" ? latest : null;
    }

    public static PaymentView Project(InvoiceRecord record, string digest, PaymentEvent[] history, DateOnly today,
        bool cancelled, bool correcting, bool test)
    {
        if (!CorrectionRules.Individual(record.Terms) || record.Terms.Correction?.Kind == "cancellation") throw Invalid();
        var revision = history.LastOrDefault()?.Revision ?? 0;
        var simulated = history.LastOrDefault(e => e.Kind == "simulate")?.BusinessDate;
        if (simulated.HasValue && simulated > today) today = simulated.Value;
        var updated = history.LastOrDefault(e => e.Kind == "terms");
        var plan = updated == null ? record.Terms.Plan : updated.Plan;
        var claim = PaymentRules.Claim(record, plan, history, today);
        if (cancelled) claim = claim with { Open = "0.00", PayNow = "0.00", Overdue = "0.00", Rates = [], Discount = null };
        var hold = history.LastOrDefault(e => e.Kind is "hold" or "release")?.Kind == "hold";
        var schedule = history.LastOrDefault(e => e.Kind == "schedule")?.Schedule;
        var previous = history.LastOrDefault(e => e.Notice?.DueOn == claim.DueOn);
        var stage = (previous?.Notice?.Stage ?? 0) + 1;
        var paid = claim.Open == "0.00";
        var active = !cancelled && !correcting && !paid;
        DateOnly? next = null;
        if (schedule != null && stage <= 3 && active)
        {
            var days = stage switch { 1 => schedule.ReminderAfter, 2 => schedule.FirstAfter, _ => schedule.SecondAfter };
            next = claim.DueOn.AddDays(days);
            if (previous != null && previous.BusinessDate >= next) next = previous.BusinessDate.AddDays(1);
        }
        var status = cancelled ? "cancelled" : correcting ? "correction" : paid ? "paid" :
            Value(claim.Overdue) > 0 ? "overdue" : Value(claim.Paid) > 0 ? "partial" : "open";
        return new(record.Id, record.Number, revision, digest, today, status, active, hold, plan, claim, schedule,
            next != null ? stage : 0, next, Pending(history), history, test);
    }

    public static PaymentNotice Reminder(InvoiceRecord document, PaymentView state)
    {
        if (!state.Active || state.Suspended || state.Intent != null ||
            state.NextDate is not DateOnly next || next > state.Today || Value(state.Claim.Overdue) <= 0) throw Conflict();
        var name = state.NextStage switch
        {
            1 => "Zahlungserinnerung",
            2 => "Erste Mahnung",
            3 => "Zweite Mahnung",
            _ => throw Conflict()
        };
        var route = document.Terms.Route;
        var destination = route.Channel == "test-bund" ? route.BuyerReference : route.Email;
        var title = name + " · " + document.Number;
        var message = "Testpostfach · " + route.Party.Name + " · " + document.Terms.Rule.Seller.Name +
            " · Für die Rechnung " + document.Number + " sind " + PaymentRules.Eur(state.Claim.Overdue) +
            " überfällig. Bitte bereits geleistete Zahlungen prüfen. Keine echte Zahlung veranlassen.";
        var receipt = Guid.CreateVersion7();
        return new(state.NextStage, state.Claim.DueOn, state.Claim.Overdue, route.Channel, destination, title, message,
            receipt, Digest(new { title, message, receipt, route.Channel, destination }));
    }
}
