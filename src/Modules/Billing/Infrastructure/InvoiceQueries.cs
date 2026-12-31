using CraftOS.Billing.Contracts.V1;
using CraftOS.Context;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private async Task<long> LastSequence(Guid tenant, Guid company, CancellationToken ct) =>
        await Documents(tenant, company).MaxAsync(r => (long?)r.Sequence, ct) ?? 0;

    public async Task<DraftRule[]> DraftRules(Guid tenant, Guid company, Guid customer, Guid order,
        DraftRuleKey key, CancellationToken ct)
    {
        (Guid User, Guid Membership) RequireSource(ModuleActor actor)
        {
            if (!Authorize(actor, company, "draft") || !actor.Can("sales.quotes.read") ||
                !actor.Can("documents.templates.read") || !actor.Can("projects.orders.read") ||
                !actor.Can("projects.contracts.read")) throw Forbidden();
            return (actor.UserId, actor.MembershipId);
        }

        // Sales and Forms open their own tenancy transactions to check publication.
        // Do not nest them in WithActor. Recheck the same membership and all eight rights in the final read.
        var caller = await gate.WithActor(tenant, actor => Task.FromResult(RequireSource(actor)), ct);
        if (order == Guid.Empty || customer == Guid.Empty || key.QuoteId == Guid.Empty ||
            key.ContractId == Guid.Empty || key.RecipientId == Guid.Empty ||
            key.QuoteRevision <= 0 || key.Edition <= 0 || key.RouteRevision <= 0) throw Invalid();
        async Task<InvoiceRoute> CurrentRoute(ModuleActor actor, BillParty party)
        {
            if (RequireSource(actor) != caller) throw Forbidden();
            var recipient = await Match(tenant, company, party, ct);
            if (!recipient.Current || recipient.Route is not { } route || route.Revision != key.RouteRevision ||
                await Steps(tenant, company).AnyAsync(r => r.OrderId == order, ct)) throw Conflict();
            return route;
        }

        var before = await sources.DraftParty(tenant, company, customer, order, key, ct);
        var projection = await Scope(tenant, company, "read", async actor =>
        {
            var route = await CurrentRoute(actor, before.Party);
            // The editor can change the service date. Only the winning revision per effective
            // date can be selected, in the same order as Applicable. Never read invoice summaries.
            var rules = Rules(tenant, company);
            var rows = await rules.Where(r => !rules.Any(other =>
                    other.Effective == r.Effective && other.Revision > r.Revision))
                .OrderByDescending(r => r.Effective).Select(r => r.Content).ToArrayAsync(ct);
            var fields = rows.Select(Decode<InvoiceRule>).Select(rule => new DraftRule(rule.Revision,
                rule.Effective, rule.Version, rule.TaxBasisPoints, rule.PaymentDays, rule.ApprovalRequired,
                rule.AutoDispatch, rule.Policy is { } policy
                    ? new DraftTaxWindow(policy.Through, policy.Regime, policy.RequireOrderReference) : null)).ToArray();
            return (route, fields);
        }, ct);

        // Two consistent observations, not an atomic snapshot across modules. Saving still revalidates.
        // Leave the first Billing transaction before re-entering Sales, Projects and CRM.
        var after = await sources.DraftParty(tenant, company, customer, order, key, ct);
        if (!before.Matches(after)) throw Conflict();
        return await Scope(tenant, company, "read", async actor =>
        {
            if (await CurrentRoute(actor, after.Party) != projection.route) throw Conflict();
            return projection.fields;
        }, ct);
    }

    public Task<InvoicePage> List(Guid tenant, Guid company, Guid? after, CancellationToken ct) =>
        Scope<InvoicePage>(tenant, company, "read", async _ =>
        {
            if (after == Guid.Empty) throw Invalid();
            var steps = Steps(tenant, company);
            var query = steps.Where(r => !steps.Any(newer => newer.FileId == r.FileId && newer.Revision > r.Revision));
            if (after is Guid cursor) query = query.Where(r => r.FileId.CompareTo(cursor) < 0);
            var rows = await query.OrderByDescending(r => r.FileId).Take(26).ToArrayAsync(ct);
            var ids = rows.Take(25).Select(r => r.FileId).ToArray();
            var issued = await Documents(tenant, company).Where(r => ids.Contains(r.FileId))
                .Select(r => new { r.FileId, r.Sequence, r.Number }).ToArrayAsync(ct);
            var accounts = await PaymentSummaries(tenant, company, rows.Take(25).Where(r => r.Status == "issued")
                .Select(r => r.FileId).ToArray(), ct);
            var items = rows.Take(25).Select(row =>
            {
                var terms = Content(row).Terms;
                var bill = issued.Where(i => i.FileId == row.FileId).ToArray();
                var recurring = terms.Months > 0;
                var next = row.Status is "active" or "paused" ? Next(terms, bill.Length) : null;
                return new InvoiceSummary(row.FileId, row.Revision, recurring ? "recurring" :
                    terms.Correction?.Kind ?? terms.Settlement?.Kind ?? "standard",
                    row.Status, terms.Order.Number, terms.Subject, terms.Route.Party.Name,
                    row.Status == "cancelled" ? "0.00" : terms.Totals.Gross,
                    row.OccurredAt, next, bill.MaxBy(i => i.Sequence)?.Number, accounts.GetValueOrDefault(row.FileId));
            }).ToArray();
            var rules = await Rules(tenant, company).OrderByDescending(r => r.Effective)
                .ThenByDescending(r => r.Revision).Select(r => r.Content).ToArrayAsync(ct);
            return new(items, rows.Length > 25 ? ids[^1] : null, rules.Select(Decode<InvoiceRule>).ToArray(),
                await LastSequence(tenant, company, ct));
        }, ct);

    private async Task<InvoiceEvidence[]> Evidence(Guid tenant, Guid company, IQueryable<IssuedInvoice> documents,
        CancellationToken ct)
    {
        var originals = await documents.OrderByDescending(r => r.Sequence)
            .Select(r => new { r.Id, r.Content, r.Format, r.Digest }).ToArrayAsync(ct);
        if (originals.Length == 0) return [];
        var ids = originals.Select(r => r.Id).ToArray();
        var formats = await db.Set<ElectronicCopy>().AsNoTracking().Where(r => r.TenantId == tenant &&
            r.CompanyId == company && ids.Contains(r.InvoiceId)).Select(r => new
            {
                r.InvoiceId, Format = new ElectronicFormat(r.Profile, r.Digest, r.XmlDigest, r.ActorId, r.OccurredAt)
            }).ToDictionaryAsync(r => r.InvoiceId, r => r.Format, ct);
        var receipts = await db.Set<TestEnvelope>().AsNoTracking().Where(r => r.TenantId == tenant &&
            r.CompanyId == company && ids.Contains(r.InvoiceId)).Select(r => new
            {
                r.InvoiceId, Receipt = new SentInvoice(r.ReceiptId, r.Channel, r.Destination, r.Digest, r.OccurredAt)
            }).ToDictionaryAsync(r => r.InvoiceId, r => r.Receipt, ct);
        var tries = await db.Set<DispatchAttempt>().AsNoTracking().Where(r => r.TenantId == tenant &&
            r.CompanyId == company && ids.Contains(r.InvoiceId)).OrderBy(r => r.Attempt).ToArrayAsync(ct);
        var byInvoice = tries.ToLookup(r => r.InvoiceId);
        return originals.Select(row => new InvoiceEvidence(Decode<InvoiceRecord>(row.Content), row.Format, row.Digest,
            byInvoice[row.Id].Select(a => new InvoiceAttempt(a.Attempt, a.Status, a.ActorId, a.OccurredAt)).ToArray(),
            receipts.GetValueOrDefault(row.Id), formats.GetValueOrDefault(row.Id))).ToArray();
    }

    public Task<FileState> Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope<FileState>(tenant, company, "read", async _ =>
        {
            var rows = await Steps(tenant, company).Where(r => r.FileId == id)
                .OrderBy(r => r.Revision).ToArrayAsync(ct);
            var latest = rows.LastOrDefault() ?? throw Missing();
            var data = Content(latest);
            var history = rows.Select(row =>
            {
                var step = Content(row);
                var terms = step.Terms;
                var tax = terms.Rule.Policy != null && row.Kind is "draft" or "edit"
                    ? new TaxAudit(terms.Rule.Revision, terms.Tax?.Selection.Mode ?? "default",
                        terms.Tax?.Selection.Reason, terms.Totals.Gross, terms.Tax?.Labor?.Positions ?? [])
                    : null;
                return new InvoiceAudit(row.Revision, row.Kind, row.Status, row.Digest, step.Reason, row.ActorId,
                    row.OccurredAt, tax);
            }).ToArray();
            var documents = await Evidence(tenant, company, Documents(tenant, company).Where(r => r.FileId == id), ct);
            var next = latest.Status is "active" or "paused" ? Next(data.Terms, documents.Length) : null;
            var balance = data.Terms.Settlement == null ? null :
                await Balance(tenant, company, documents.Reverse().Select(i => i.Document).ToArray(), ct);
            var corrections = CorrectionRules.Account(documents);
            var account = latest.Status == "issued" && corrections?.ActiveId is Guid invoice
                ? (await Account(tenant, company, invoice, ct)).View : null;
            return new(id, latest.Revision, latest.Digest, latest.Status, data.Terms, data.PreparedBy, data.Approval,
                next, history, documents, balance, corrections, account);
        }, ct);

    public Task<InvoiceCopy> Download(Guid tenant, Guid company, Guid invoice, bool delivered, CancellationToken ct) =>
        Scope<InvoiceCopy>(tenant, company, "read", async _ =>
        {
            var row = await Documents(tenant, company).SingleOrDefaultAsync(r => r.Id == invoice, ct) ?? throw Missing();
            var content = delivered ? await db.Set<TestEnvelope>().AsNoTracking().Where(r => r.TenantId == tenant &&
                r.CompanyId == company && r.InvoiceId == invoice && r.Digest == row.Digest).Select(r => r.Original)
                .SingleOrDefaultAsync(ct) ?? throw Missing() : row.Original;
            if (Hash(content) != row.Digest) throw Unavailable();
            return new(content, row.Format, row.Number, row.Digest);
        }, ct);
}
