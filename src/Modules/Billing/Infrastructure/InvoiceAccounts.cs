using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private sealed record AccountData(InvoiceRecord Record, PaymentView View);

    private IQueryable<PaymentActivity> Activity(Guid tenant, Guid company) => db.Set<PaymentActivity>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);

    private async Task<PaymentEvent[]> AccountEvents(Guid tenant, Guid company, Guid invoice, CancellationToken ct)
    {
        var rows = await Activity(tenant, company).Where(r => r.InvoiceId == invoice)
            .OrderBy(r => r.Revision).ToArrayAsync(ct);
        return DecodeActivity(rows);
    }

    private async Task<Dictionary<Guid, PaymentSummary>> PaymentSummaries(Guid tenant, Guid company,
        Guid[] active, CancellationToken ct)
    {
        if (active.Length == 0) return [];
        var documents = Documents(tenant, company);
        var docs = await documents.Where(r => active.Contains(r.FileId) &&
            (r.Purpose == "standard" || r.Purpose == "replacement"))
            .Where(r => !documents.Any(other => other.SourceId == r.Id && other.Purpose == "cancellation"))
            .Select(r => new { r.Id, r.FileId, r.Content }).ToArrayAsync(ct);
        var ids = docs.Select(d => d.Id).ToArray();
        var rows = await Activity(tenant, company).Where(r => ids.Contains(r.InvoiceId))
            .OrderBy(r => r.Revision).ToArrayAsync(ct);
        var events = rows.ToLookup(e => e.InvoiceId);
        var day = Day(Now());
        return docs.ToDictionary(d => d.FileId, d =>
        {
            var record = Decode<InvoiceRecord>(d.Content);
            if (record.FileId != d.FileId || record.Id != d.Id || record.Terms.Order.CompanyId != company)
                throw Unavailable();
            var view = PaymentHistory.Project(record, "", DecodeActivity(events[d.Id]), day, false, false, adapters.Enabled);
            return new PaymentSummary(view.Status, view.Claim.Open, view.Claim.DueOn, view.Suspended, view.Intent != null,
                view.NextDate <= view.Today && view.Intent == null && !view.Suspended);
        });
    }

    private static PaymentEvent[] DecodeActivity(IEnumerable<PaymentActivity> rows) =>
        rows.Select((row, i) =>
        {
            var entry = Decode<PaymentEvent>(row.Content);
            if (row.Revision != i + 1 || entry.Revision != row.Revision || row.Id != entry.Id ||
                row.ActorId != entry.ActorId || row.Kind != entry.Kind || row.OccurredAt != entry.OccurredAt ||
                row.Reference != entry.Reference || row.Channel != entry.Channel || row.IntentId != entry.IntentId)
                throw Unavailable();
            return entry;
        }).ToArray();

    private async Task<AccountData> Account(Guid tenant, Guid company, Guid invoice, CancellationToken ct)
    {
        var query = Documents(tenant, company);
        var row = await query.Where(r => r.Id == invoice).Select(r =>
            new { r.FileId, r.Content, r.Digest, r.OrderId, r.Purpose, r.Number }).SingleOrDefaultAsync(ct) ?? throw Missing();
        if (row.Purpose is not ("standard" or "replacement")) throw Invalid();
        var record = Decode<InvoiceRecord>(row.Content);
        if (record.Id != invoice || record.FileId != row.FileId || record.Terms.Order.CompanyId != company ||
            record.Terms.Order.OrderId != row.OrderId || record.Number != row.Number) throw Unavailable();
        var last = await Latest(tenant, company, row.FileId, ct);
        var cancelled = await query.AnyAsync(r => r.SourceId == invoice && r.Purpose == "cancellation", ct);
        var history = await AccountEvents(tenant, company, invoice, ct);
        var today = Day(Now());
        var digest = Digest(new { invoice, row.Digest, last.Revision, last.Status, history, today });
        return new(record, PaymentHistory.Project(record, digest, history, today, cancelled,
            last.Status != "issued", adapters.Enabled));
    }

    private void AppendPayment(Guid tenant, Guid company, Guid invoice, Guid? request, string digest, PaymentEvent entry) =>
        db.Add(new PaymentActivity(tenant, company, invoice, entry.Revision, entry.Id, request, entry.Kind, entry.Channel,
            entry.Reference, entry.IntentId, digest, JsonSerializer.Serialize(entry), entry.ActorId, entry.OccurredAt));

    public Task<PaymentView> Receivable(Guid tenant, Guid company, Guid invoice, CancellationToken ct) =>
        Scope(tenant, company, "read", async _ => (await Account(tenant, company, invoice, ct)).View, ct);

    public async Task<TransferSlip> TransferCode(Guid tenant, Guid company, Guid invoice, CancellationToken ct)
    {
        var data = await Scope(tenant, company, "read", _ => Account(tenant, company, invoice, ct), ct);
        if (!data.View.Active || data.View.Intent != null) throw Conflict();
        var bank = PaymentRules.Transfer(data.Record, data.View.Claim.PayNow);
        return new(bank.Name, bank.Iban, bank.Reference, bank.Amount, bank.Error,
            bank.Payload == null ? null : paymentRenderer.Render(bank.Payload));
    }

    private static void InputShape(PaymentCommand input)
    {
        var action = input.Action;
        if (!input.Confirmed || input.RequestId == Guid.Empty || input.Revision < 0 ||
            action is not ("terms" or "schedule" or "hold" or "release" or "collect" or "connect" or "remind" or "simulate") ||
            (action == "terms") != (input.Plan != null) || (action == "schedule") != (input.Schedule != null) ||
            (action == "collect") != (input.Reference != null) || (action == "collect") != (input.PaidOn != null) ||
            (action == "connect") != (input.Channel != null) ||
            (action is "collect" or "connect") != (input.Amount != null) ||
            (action == "simulate") != (input.TestDate != null)) throw Invalid();
    }

    public async Task<PaymentView> Payment(Guid tenant, Guid company, Guid invoice, PaymentCommand input, CancellationToken ct)
    {
        InputShape(input);
        var action = input.Action!;
        await Check(tenant, company, action, ct);
        var digest = Digest(new { invoice, input });
        BillParty? party = null;
        if (action == "remind")
        {
            var customer = await Scope(tenant, company, "read", async _ =>
                (await Account(tenant, company, invoice, ct)).Record.Terms.Order.CustomerId, ct);
            party = await sources.DeliveryParty(tenant, customer, ct);
        }
        await Scope(tenant, company, action, async actor =>
        {
            var previous = await Activity(tenant, company).SingleOrDefaultAsync(r => r.RequestId == input.RequestId, ct);
            if (previous != null)
                return previous.ActorId == actor.UserId && previous.RequestDigest == digest ? true : throw Conflict();
            var (record, view) = await Account(tenant, company, invoice, ct);
            if (!view.Active || input.Revision != view.Revision || input.Digest != view.Digest) throw Conflict();
            if (view.Intent != null && action is not ("hold" or "release")) throw Conflict();
            var reason = action is "terms" or "schedule" or "hold" or "release" or "simulate"
                ? Text(input.Reason, 300) : Optional(input.Reason, 300);
            var entry = new PaymentEvent(view.Revision + 1, Guid.CreateVersion7(), action, actor.UserId, Now(),
                view.Today, reason);
            switch (action)
            {
                case "terms":
                    if (view.History.Any(e => e.Kind is "receipt" or "remind")) throw Conflict();
                    var plan = input.Plan == new PaymentPlan("standard") ? null : PaymentRules.Validate(input.Plan, record.Terms);
                    if (Digest(plan) == Digest(view.Plan)) throw Conflict();
                    entry = entry with { Plan = plan };
                    break;
                case "schedule":
                    if (view.Schedule == input.Schedule) throw Conflict();
                    entry = entry with { Schedule = PaymentRules.Schedule(input.Schedule) };
                    break;
                case "hold" or "release":
                    if ((action == "hold") == view.Suspended) throw Conflict();
                    break;
                case "collect":
                    var paidOn = input.PaidOn!.Value;
                    if (paidOn < record.IssuedOn || paidOn > view.Today) throw Invalid();
                    var reference = ProgressRules.Reference(input.Reference);
                    if (await Activity(tenant, company).AnyAsync(e => e.Channel == "bank" && e.Reference == reference, ct) ||
                        await Payments(tenant, company).AnyAsync(e => e.Reference == reference, ct)) throw Conflict();
                    var paid = Money(ProgressRules.PositiveAmount(input.Amount));
                    entry = entry with { Kind = "receipt", Channel = "bank", Reference = reference, PaidOn = paidOn,
                        Amount = paid, Discount = PaymentRules.Allowance(view.Claim, paid, paidOn) };
                    break;
                case "connect":
                    if (!adapters.Enabled) throw Forbidden();
                    if (input.Channel is not ("online" or "till")) throw Invalid();
                    var expected = Money(ProgressRules.PositiveAmount(input.Amount));
                    if (expected != view.Claim.PayNow) throw Conflict();
                    entry = entry with { Kind = "intent", Channel = input.Channel, Amount = expected };
                    break;
                case "remind":
                    var route = record.Terms.Route;
                    if (party == null || party != route.Party || (await Match(tenant, company, party, ct)).Route != route ||
                        actor.Companies.Single(c => c.Id == company).Name != record.Terms.Rule.Seller.Name) throw Conflict();
                    entry = entry with { Notice = PaymentHistory.Reminder(record, view) };
                    break;
                case "simulate":
                    if (!adapters.Enabled) throw Forbidden();
                    var day = input.TestDate!.Value;
                    if (day <= view.Today || day > record.IssuedOn.AddDays(1095)) throw Invalid();
                    entry = entry with { BusinessDate = day };
                    break;
                default: throw Invalid();
            }
            AppendPayment(tenant, company, invoice, input.RequestId, digest, entry);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return await Receivable(tenant, company, invoice, ct);
    }

    public async Task<ProviderNotice> TestReply(Guid tenant, Guid company, Guid invoice, TestPaymentReply input,
        CancellationToken ct)
    {
        await Check(tenant, company, "simulate", ct);
        var view = await Receivable(tenant, company, invoice, ct);
        return adapters.Issue(tenant, company, invoice, view, input);
    }

    public async Task<PaymentView> ConfirmPayment(Guid tenant, Guid company, Guid invoice, ProviderNotice input,
        CancellationToken ct)
    {
        adapters.Verify(tenant, company, invoice, input);
        var digest = Digest(new { invoice, input });
        await Scope(tenant, company, "connect", async actor =>
        {
            var events = Activity(tenant, company);
            if (await events.AnyAsync(e => e.InvoiceId == invoice && e.IntentId == input.IntentId &&
                e.RequestDigest == digest, ct)) return true;
            var view = (await Account(tenant, company, invoice, ct)).View;
            if (!view.Active || view.Intent is not { } intent || intent.Id != input.IntentId ||
                input.InvoiceNumber != view.InvoiceNumber || input.Channel != intent.Channel || input.Amount != intent.Amount ||
                input.Currency != "EUR" || input.Date != view.Today || input.Status is not ("confirmed" or "pending" or "declined"))
                throw Conflict();
            var entry = new PaymentEvent(view.Revision + 1, Guid.CreateVersion7(), input.Status, actor.UserId,
                Now(), view.Today, Channel: input.Channel, IntentId: input.IntentId);
            if (input.Status == "confirmed")
            {
                var reference = ProgressRules.Reference(input.Reference);
                if (await events.AnyAsync(e => e.Channel == input.Channel && e.Reference == reference, ct)) throw Conflict();
                entry = entry with { Kind = "receipt", Reference = reference, PaidOn = input.Date, Amount = input.Amount,
                    Discount = PaymentRules.Allowance(view.Claim, input.Amount, input.Date) };
            }
            AppendPayment(tenant, company, invoice, null, digest, entry);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return await Receivable(tenant, company, invoice, ct);
    }
}
