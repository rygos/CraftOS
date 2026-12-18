using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.GoodsRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice
{
    public Task<ClaimSheet> OpenComplaint(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        OpenClaim input, CancellationToken ct) =>
        Scope(tenant, company, "claim-open", async actor =>
        {
            var source = await SourceFor(actor, company, orderId, demandId, receiptId, true, ct);
            if (input.RequestId == Guid.Empty) throw Invalid();
            var reason = Text(input.Reason, 300);
            var quantity = Amount(input.Quantity);
            var claims = Rows<SupplierClaim>(tenant, company);
            var prior = await claims.SingleOrDefaultAsync(c => c.RequestId == input.RequestId, ct);
            if (prior != null)
            {
                if (prior.ReceiptId != receiptId || prior.ActorId != actor.UserId || prior.Quantity != quantity ||
                    prior.Reason != reason) throw Conflict();
                return await Sheet(actor, source, ct);
            }
            var cancelled = Rows<ClaimStep>(tenant, company).Where(s => s.Action == "cancel");
            var used = await claims.Where(c => c.ReceiptId == receiptId &&
                !cancelled.Any(s => s.ClaimId == c.Id)).SumAsync(c => c.Quantity, ct);
            CheckAmount(source.Receipt.Quantity - used, quantity, source.Posting?.Serial != null || source.Place.Serial);
            db.Add(new SupplierClaim(tenant, company, Guid.CreateVersion7(), input.RequestId, source.Receipt.SupplierId,
                receiptId, Guid.NewGuid(), quantity, reason, actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Sheet(actor, source, ct);
        }, ct);

    private async Task<SupplierClaim> ClaimAt(Guid tenant, Guid company, Guid receiptId, Guid id, CancellationToken ct) =>
        await Rows<SupplierClaim>(tenant, company).SingleOrDefaultAsync(c =>
            c.ReceiptId == receiptId && c.Id == id, ct) ?? throw Missing();

    public Task<ClaimSheet> RecordDecision(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        Guid claimId, ChangeClaim input, CancellationToken ct)
    {
        var change = ClaimRules.Normalize(input);
        var operation = change.Action switch
        {
            "cancel" => "claim-cancel",
            "credit" => "claim-credit",
            _ => "claim-review"
        };
        return Scope(tenant, company, operation, async actor =>
        {
            var source = await SourceFor(actor, company, orderId, demandId, receiptId, true, ct);
            var claim = await ClaimAt(tenant, company, receiptId, claimId, ct);
            var steps = Rows<ClaimStep>(tenant, company);
            var prior = await steps.SingleOrDefaultAsync(s => s.RequestId == change.RequestId, ct);
            if (prior != null)
            {
                if (prior.ActorId != actor.UserId || prior.ClaimId != claimId || prior.Revision - 1 != change.Revision ||
                    prior.Action != change.Action || prior.Reason != change.Reason || prior.Net != change.Net ||
                    prior.Reference != change.Reference) throw Conflict();
                return await Sheet(actor, source, ct);
            }
            var last = await steps.Where(s => s.ClaimId == claimId).OrderByDescending(s => s.Revision)
                .FirstOrDefaultAsync(ct);
            if ((last?.Revision ?? 0L) != change.Revision) throw Conflict();
            var dispatched = source.Stocked
                ? (await receiving.Returned(tenant, company, [claim.PostingId], ct)).ContainsKey(claim.PostingId)
                : await steps.AnyAsync(s => s.ClaimId == claimId && s.Action == "dispatch", ct);
            var status = ClaimRules.Status(dispatched, last?.Action);
            ClaimRules.CheckChange(status, change.Action!, last?.ActorId == actor.UserId);
            if (change.Action == "credit" && await steps.AnyAsync(s => s.SupplierId == claim.SupplierId &&
                s.Reference == change.Reference && s.Action == "credit" && !steps.Any(t =>
                    t.ClaimId == s.ClaimId && t.Revision == s.Revision + 1 && t.Action == "decline"), ct))
                throw Conflict();
            db.Add(new ClaimStep(tenant, company, claimId, change.Revision + 1, change.RequestId,
                claim.SupplierId, change.Action!, change.Reason!, change.Reference, change.Net, actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Sheet(actor, source, ct);
        }, ct);
    }
}
