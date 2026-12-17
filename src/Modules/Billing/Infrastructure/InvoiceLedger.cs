using System.Data;
using System.Text.Json;
using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using CraftOS.Postgres;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger(BillingDbContext db, ITenantGate gate, BillingSources sources,
    IInvoicePrinter printer, TimeProvider clock, TestMailbox mailbox, IElectronicFiles electronic,
    TestPayments adapters, IPaymentRenderer paymentRenderer) : IBilling
{
    private sealed record StoredStep(InvoiceTerms Terms, Guid PreparedBy, long DraftRevision, string RequestDigest,
        InvoiceReview? Approval, string? Reason);

    private DateTime Now()
    {
        var time = clock.GetUtcNow().UtcDateTime;
        return time.AddTicks(-(time.Ticks % 10));
    }

    private static T Decode<T>(string text) where T : class =>
        JsonSerializer.Deserialize<T>(text) ?? throw Unavailable();

    private static bool Readable(ModuleActor actor) =>
        actor.Can("billing.invoices.read") && actor.Can("crm.customers.read") && actor.Can("crm.addresses.read");

    private static InvoiceRights Rights(ModuleActor actor) => new(actor.Can("billing.rules.manage"),
        actor.Can("billing.recipients.verify"), actor.Can("billing.invoices.edit"), actor.Can("billing.invoices.approve"),
        actor.Can("billing.invoices.issue"), actor.Can("billing.plans.manage"), actor.Can("billing.plans.run"),
        actor.Can("billing.invoices.send"), actor.Can("billing.payments.record"),
        actor.Can("billing.tax.publish"), actor.Can("billing.tax.assess"),
        actor.Can("billing.formats.create"), actor.Can("billing.incoming.read"), actor.Can("billing.incoming.receive"),
        actor.Can("billing.incoming.original"), actor.Can("billing.incoming.transfer"), actor.Can("billing.purchases.read"),
        actor.Can("billing.invoices.correct"), actor.Can("billing.payments.manage"),
        actor.Can("billing.payments.connect"), actor.Can("billing.reminders.manage"), actor.Can("billing.reminders.send"),
        actor.Can("billing.payments.simulate"));

    private static bool Authorize(ModuleActor actor, Guid company, string action)
    {
        if (!Readable(actor) || !actor.Companies.Any(c => c.Id == company)) return false;
        var rights = Rights(actor);
        return action switch
        {
            "read" => true,
            "rules" => rights.Configure,
            "verify" => rights.Verify,
            "draft" or "edit" or "submit" => rights.Edit,
            "cancel" or "replace" or "withdraw" => rights.Correct && rights.Edit,
            "approve" or "reject" => rights.Approve,
            "issue" => rights.Issue,
            "pause" or "resume" => rights.Plans,
            "run" => rights.Process && rights.Issue,
            "dispatch" => rights.Dispatch,
            "payment" => rights.RecordPayments,
            "terms" => rights.ManagePayments,
            "collect" => rights.RecordPayments,
            "connect" => rights.ConnectPayments && rights.RecordPayments,
            "simulate" => rights.SimulatePayments,
            "schedule" or "hold" or "release" => rights.ManageReminders,
            "remind" => rights.SendReminders,
            "format" => rights.CreateFormat,
            "incoming" => rights.ReadIncoming,
            "receive" => rights.ReadIncoming && rights.ReceiveIncoming,
            "archive" => rights.ReadIncoming && rights.DownloadIncoming,
            "transfer" => rights.ReadIncoming && rights.TransferIncoming,
            "purchases" => rights.ReadPurchases,
            _ => false
        };
    }

    private Task<bool> Check(Guid tenant, Guid company, string action, CancellationToken ct) =>
        gate.WithActor(tenant, actor => Task.FromResult(Authorize(actor, company, action) ? true : throw Forbidden()), ct);

    private Task<T> Scope<T>(Guid tenant, Guid company, string action, Func<ModuleActor, Task<T>> handle,
        CancellationToken ct)
    {
        var readOnly = action is "read" or "incoming" or "archive" or "purchases";
        return db.RunScoped(gate, tenant, "billing." + action,
        actor => Authorize(actor, company, action), async actor =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('craftos.company_id', {company.ToString()}, true)", ct);
            if (!readOnly)
            {
                // All writers for the same company see the last committed revision before allocating a number.
                var series = $"{tenant:N}/{company:N}";
                await db.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext('craftos.billing'), hashtext({series}))", ct);
            }
            return await handle(actor);
        }, ct, readOnly ? IsolationLevel.RepeatableRead : IsolationLevel.ReadCommitted);
    }

    private IQueryable<InvoiceStep> Steps(Guid tenant, Guid company) => db.Set<InvoiceStep>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);
    private IQueryable<IssuedInvoice> Documents(Guid tenant, Guid company) => db.Set<IssuedInvoice>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);
    private IQueryable<CompanyRule> Rules(Guid tenant, Guid company) => db.Set<CompanyRule>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);
    private IQueryable<RecipientRoute> Routes(Guid tenant, Guid company, Guid customer) =>
        db.Set<RecipientRoute>().AsNoTracking().Where(r => r.TenantId == tenant && r.CompanyId == company &&
            r.CustomerId == customer).OrderByDescending(r => r.Revision);

    public Task<BillingIndex> Index(Guid tenant, CancellationToken ct) =>
        gate.WithActor(tenant, actor => !Readable(actor) ? throw Forbidden() : Task.FromResult(new BillingIndex(
            actor.Companies.Select(c => new InvoiceCompany(c.Id, c.Name)).ToArray(),
            Rights(actor), Day(Now()), Zone)), ct);

    public Task<InvoiceRule> Configure(Guid tenant, Guid company, SetInvoiceRule input, CancellationToken ct) =>
        Scope(tenant, company, "rules", async actor =>
        {
            if (input.Policy != null && !Rights(actor).PublishTaxRules) throw Forbidden();
            var history = await Rules(tenant, company).OrderByDescending(r => r.Revision)
                .Select(r => r.Content).ToArrayAsync(ct);
            var prior = history.Select(Decode<InvoiceRule>).ToArray();
            if ((prior.FirstOrDefault()?.Revision ?? 0) != input.Revision) throw Conflict();
            var rule = Rule(actor.Companies.Single(c => c.Id == company), input, actor.UserId, Now());
            InvoiceTax.CheckWindow(rule, prior);
            db.Add(new CompanyRule(tenant, company, rule.Revision, rule.Effective, JsonSerializer.Serialize(rule),
                actor.UserId, rule.VerifiedAt));
            await db.SaveChangesAsync(ct);
            return rule;
        }, ct);

    private async Task<InvoiceRule> Applicable(Guid tenant, Guid company, DateOnly on, ModuleActor actor, CancellationToken ct)
    {
        var row = await Rules(tenant, company).Where(r => r.Effective <= on).OrderByDescending(r => r.Effective)
            .ThenByDescending(r => r.Revision).FirstOrDefaultAsync(ct) ?? throw Conflict();
        var rule = Decode<InvoiceRule>(row.Content);
        InvoiceTax.CheckDate(rule, on);
        if (rule.Seller.Name != actor.Companies.Single(c => c.Id == company).Name) throw Conflict();
        return rule;
    }

    public async Task<InvoiceRoute> Verify(Guid tenant, Guid company, Guid customer, SetInvoiceRecipient input, CancellationToken ct)
    {
        await Check(tenant, company, "verify", ct);
        var party = await sources.Party(tenant, customer, ct);
        return await Scope(tenant, company, "verify", async actor =>
        {
            var current = await Routes(tenant, company, customer).FirstOrDefaultAsync(ct);
            if ((current?.Revision ?? 0) != input.Revision) throw Conflict();
            var route = Route(party, input, actor.UserId, Now());
            db.Add(new RecipientRoute(tenant, company, customer, route.Revision, JsonSerializer.Serialize(route),
                actor.UserId, route.VerifiedAt));
            await db.SaveChangesAsync(ct);
            return route;
        }, ct);
    }

    private async Task<RecipientCheck> Match(Guid tenant, Guid company, BillParty party, CancellationToken ct)
    {
        var current = await Routes(tenant, company, party.CustomerId).FirstOrDefaultAsync(ct);
        var route = current == null ? null : Decode<InvoiceRoute>(current.Content);
        return new(party, route, route?.Party == party);
    }

    public async Task<RecipientCheck> Recipient(Guid tenant, Guid company, Guid customer, CancellationToken ct)
    {
        await Check(tenant, company, "read", ct);
        var party = await sources.Party(tenant, customer, ct);
        return await Scope(tenant, company, "read", _ => Match(tenant, company, party, ct), ct);
    }

    public async Task<InvoiceInput> Source(Guid tenant, Guid company, Guid customer, Guid order, CancellationToken ct)
    {
        await Check(tenant, company, "read", ct);
        var (entry, party) = await sources.Load(tenant, company, customer, order, ct);
        return await Scope(tenant, company, "read", async _ =>
            new InvoiceInput(entry, await Match(tenant, company, party, ct), await Steps(tenant, company)
                .Where(r => r.OrderId == order && r.Revision == 1).Select(r => (Guid?)r.FileId).SingleOrDefaultAsync(ct)), ct);
    }

    private async Task<InvoiceTerms> Prepare(Guid tenant, Guid company, (BillableOrder Order, BillParty Party) source,
        InvoiceDraft draft, ModuleActor actor, CancellationToken ct, Guid? file = null)
    {
        if (draft.Months != 0 && !Rights(actor).Plans || draft.Tax != null && !Rights(actor).AssessTax) throw Forbidden();
        var route = await Match(tenant, company, source.Party, ct);
        var rule = await Applicable(tenant, company, draft.ServiceDate, actor, ct);
        var terms = Terms(new(source.Order, route), rule, draft);
        if (draft.Progress != null)
        {
            var account = file.HasValue ? await Progress(tenant, company, file.Value, terms, ct, draft.Tax) :
                ProgressRules.Account([], []);
            terms = ProgressRules.Settle(terms, draft.Progress, account);
        }
        if (draft.Plan != null && !Rights(actor).ManagePayments) throw Forbidden();
        terms = InvoiceTax.Assess(terms, draft.Tax, actor.UserId, Now());
        return terms with { Plan = PaymentRules.Validate(draft.Plan, terms) };
    }

    private async Task<InvoiceStep> Latest(Guid tenant, Guid company, Guid file, CancellationToken ct) =>
        await Steps(tenant, company).Where(r => r.FileId == file).OrderByDescending(r => r.Revision)
            .FirstOrDefaultAsync(ct) ?? throw Missing();

    private static StoredStep Content(InvoiceStep row)
    {
        var data = Decode<StoredStep>(row.Content);
        if (row.Digest != Fingerprint(row.FileId, data) || row.OrderId != data.Terms.Order.OrderId ||
            row.CustomerId != data.Terms.Order.CustomerId || row.CompanyId != data.Terms.Order.CompanyId)
            throw Unavailable();
        return data;
    }

    private static string Fingerprint(Guid id, StoredStep data) =>
        Digest(new { id, data.PreparedBy, data.DraftRevision, data.Terms });

    private InvoiceStep Append(Guid tenant, Guid company, Guid id, long revision, Guid? request, string action,
        string status, StoredStep data, Guid actor, DateTime at)
    {
        var record = new InvoiceStep(tenant, company, id, revision, data.Terms.Order.CustomerId, data.Terms.Order.OrderId,
            request, action, status, JsonSerializer.Serialize(data), Fingerprint(id, data), actor, at);
        db.Add(record);
        return record;
    }
}
