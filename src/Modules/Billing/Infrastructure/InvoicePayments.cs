using CraftOS.Billing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    private IQueryable<PaymentEntry> Payments(Guid tenant, Guid company) => db.Set<PaymentEntry>().AsNoTracking()
        .Where(r => r.TenantId == tenant && r.CompanyId == company);

    private async Task<ProgressAccount> Balance(Guid tenant, Guid company, InvoiceRecord[] records, CancellationToken ct)
    {
        if (records.Length == 0) return ProgressRules.Account([], []);
        var ids = records.Select(r => r.Id).ToArray();
        var rows = await Payments(tenant, company).Where(r => ids.Contains(r.InvoiceId))
            .OrderBy(r => r.OccurredAt).ThenBy(r => r.Id).ToArrayAsync(ct);
        var payments = rows.Select(r => new InvoicePayment(r.Id, r.InvoiceId, r.Reference, r.PaidOn, Money(r.Amount),
            r.ActorId, r.OccurredAt)).ToArray();
        return ProgressRules.Account(records, payments);
    }

    private async Task<InvoiceRecord[]> PriorDocuments(Guid tenant, Guid company, Guid file, CancellationToken ct)
    {
        var entries = await Documents(tenant, company).Where(r => r.FileId == file)
            .OrderBy(r => r.Sequence).Select(r => new { r.Id, r.OrderId, r.Content }).ToArrayAsync(ct);
        return entries.Select(row =>
        {
            var record = Decode<InvoiceRecord>(row.Content);
            if (record.Id != row.Id || record.FileId != file || record.Terms.Order.OrderId != row.OrderId ||
                record.Terms.Order.CompanyId != company) throw Unavailable();
            return record;
        }).ToArray();
    }

    private async Task<ProgressAccount> Progress(Guid tenant, Guid company, Guid file, InvoiceTerms terms,
        CancellationToken ct, TaxDraft? draft = null)
    {
        var records = await PriorDocuments(tenant, company, file, ct);
        if (records.Any(r => r.Terms.Order.OrderId != terms.Order.OrderId ||
            r.Terms.Order.CustomerId != terms.Order.CustomerId ||
            r.Terms.Route.Party.RecipientId != terms.Route.Party.RecipientId)) throw Conflict();
        var current = draft ?? terms.Tax?.Selection;
        var preceding = records.LastOrDefault()?.Terms;
        if (preceding?.Settlement is { Kind: not "partial" } &&
            ((preceding.Tax?.Selection.Mode ?? "regular") != (current?.Mode ?? "regular") ||
             preceding.Tax?.Selection.Exemption != current?.Exemption?.Trim() ||
             preceding.Tax?.Selection.Reverse?.VatId != current?.Reverse?.VatId?.Trim().ToUpperInvariant())) throw Conflict();
        return await Balance(tenant, company, records, ct);
    }

    public async Task<FileState> RecordPayment(Guid tenant, Guid company, Guid id, RecordInvoicePayment input,
        CancellationToken ct)
    {
        if (!input.Confirmed || input.RequestId == Guid.Empty || input.InvoiceId == Guid.Empty ||
            input.PaidOn.Year is < 2000 or > 2199 || input.BalanceDigest == null) throw Invalid();
        var amount = ProgressRules.PositiveAmount(input.Amount);
        var reference = ProgressRules.Reference(input.Reference);
        var digest = Digest(new { id, input });
        await Scope(tenant, company, "payment", async actor =>
        {
            var entries = Payments(tenant, company);
            var prior = await entries.SingleOrDefaultAsync(p => p.RequestId == input.RequestId, ct);
            if (prior != null)
                return prior.Digest == digest && prior.ActorId == actor.UserId ? true : throw Conflict();
            var records = await PriorDocuments(tenant, company, id, ct);
            var account = await Balance(tenant, company, records, ct);
            var item = account.Items.SingleOrDefault(r => r.Id == input.InvoiceId) ?? throw Missing();
            var now = Now();
            if (input.PaidOn < item.IssuedOn || input.PaidOn > Day(now)) throw Invalid();
            if (account.Digest != input.BalanceDigest || item.Superseded || amount > Value(item.OpenGross) ||
                await entries.AnyAsync(p => p.Reference == reference, ct) ||
                await Activity(tenant, company).AnyAsync(e => e.Channel == "bank" && e.Reference == reference, ct))
                throw Conflict();
            db.Add(new PaymentEntry(tenant, company, Guid.CreateVersion7(), item.Id, input.RequestId, reference,
                input.PaidOn, amount, digest, actor.UserId, now));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return await Read(tenant, company, id, ct);
    }
}
