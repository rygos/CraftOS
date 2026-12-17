using CraftOS.Billing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Billing.InvoiceRules;
using static CraftOS.Context.ModuleException;

namespace CraftOS.Billing.Infrastructure;

public sealed partial class InvoiceLedger
{
    public async Task<FileState> Correct(Guid tenant, Guid company, Guid id, PrepareCorrection input, CancellationToken ct)
    {
        if (!input.Confirmed || input.InvoiceId == Guid.Empty || input.Action is not ("cancel" or "replace" or "withdraw") ||
            (input.Action == "replace") != (input.NetAmounts != null)) throw Invalid();
        var reason = Text(input.Reason, 300);
        await Scope(tenant, company, input.Action, async actor =>
        {
            var row = await Latest(tenant, company, id, ct);
            Expect(row, input.Revision, input.Digest);
            var current = Content(row);
            if (!CorrectionRules.Individual(current.Terms)) throw Conflict();
            var issued = await Documents(tenant, company).Where(r => r.FileId == id)
                .OrderByDescending(r => r.Sequence).FirstOrDefaultAsync(ct) ?? throw Conflict();
            if (issued.Id != input.InvoiceId || issued.Digest != input.InvoiceDigest) throw Conflict();
            if (input.Action == "cancel")
            {
                var history = await AccountEvents(tenant, company, issued.Id, ct);
                if (history.Any(entry => entry.Kind == "receipt") || PaymentHistory.Pending(history) != null)
                    throw Conflict();
            }
            var record = Decode<InvoiceRecord>(issued.Content);
            if (Hash(issued.Original) != issued.Digest || record.Id != issued.Id || record.Number != issued.Number ||
                record.FileId != id || record.Revision != issued.Revision || record.Terms.Order.CompanyId != company)
                throw Unavailable();
            var now = Now();
            var next = row.Revision + 1;
            var status = "draft";
            StoredStep draft;
            if (input.Action == "withdraw")
            {
                if (current.Terms.Correction == null || row.Status is not ("draft" or "submitted" or "approved" or "rejected"))
                    throw Conflict();
                var basis = await Steps(tenant, company).SingleAsync(r => r.FileId == id && r.Revision == record.Revision, ct);
                if (basis.Kind != "issue" || basis.Status is not ("issued" or "cancelled")) throw Unavailable();
                status = basis.Status;
                draft = Content(basis) with { Reason = reason };
            }
            else
            {
                if (row.Status != (input.Action == "cancel" ? "issued" : "cancelled") ||
                    Digest(current.Terms) != Digest(record.Terms)) throw Conflict();
                if (input.Action == "replace" && record.Terms.Tax != null && !Rights(actor).AssessTax) throw Forbidden();
                var terms = input.Action == "cancel" ? CorrectionRules.Cancel(record, issued.Digest, next) :
                    CorrectionRules.Replace(record, issued.Digest, next, input.NetAmounts, actor.UserId, now);
                draft = new(terms, actor.UserId, next, current.RequestDigest, null, reason);
            }
            Append(tenant, company, id, next, null, input.Action, status, draft, actor.UserId, now);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        return await Read(tenant, company, id, ct);
    }
}
