using CraftOS.Context;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.GoodsRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : ISupplierClaims
{
    private sealed record ClaimSource(Shipment Shipment, GoodsReceipt Receipt, DeliveryPlace Place,
        GoodsPosting? Posting)
    {
        public bool Stocked => Posting != null;
    }

    private async Task<ClaimSource> SourceFor(ModuleActor actor, Guid company, Guid orderId, Guid demandId,
        Guid receiptId, bool write, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var shipment = await ShipmentFor(actor, company, orderId, demandId, ct);
        var receipt = await Rows<GoodsReceipt>(tenant, company).SingleOrDefaultAsync(r =>
            r.Id == receiptId && r.OrderId == orderId && r.DemandId == demandId, ct) ?? throw Missing();
        var place = shipment.Places.SingleOrDefault(p => p.PlaceId == receipt.PlaceId) ?? throw Missing();
        if (write && !place.Writable) throw Forbidden();
        if (place.AccountId != receipt.AccountId) throw Conflict();
        var status = await Rows<GoodsDecision>(tenant, company).Where(v => v.ReceiptId == receiptId)
            .OrderByDescending(v => v.Revision).Select(v => v.Status).FirstOrDefaultAsync(ct);
        if (status is not ("accepted" or "rejected")) throw Conflict();
        var posted = await receiving.Posted(tenant, company, [receipt.PostingId], ct);
        var posting = posted.GetValueOrDefault(receipt.PostingId);
        if (status == "accepted" && receipt.AccountId != null && posting == null) throw Conflict();
        return new ClaimSource(shipment, receipt, place, posting);
    }

    public Task<ClaimSheet> Claims(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        CancellationToken ct) =>
        Scope(tenant, company, "claims", async actor =>
        {
            var source = await SourceFor(actor, company, orderId, demandId, receiptId, false, ct);
            return await Sheet(actor, source, ct);
        }, ct);

    private async Task<ClaimSheet> Sheet(ModuleActor actor, ClaimSource source, CancellationToken ct)
    {
        var receipt = source.Receipt;
        var tenant = actor.TenantId;
        var company = receipt.CompanyId;
        var claims = await Rows<SupplierClaim>(tenant, company).Where(c => c.ReceiptId == receipt.Id)
            .OrderByDescending(c => c.Id).ToArrayAsync(ct);
        var ids = claims.Select(c => c.Id).ToArray();
        var steps = await Rows<ClaimStep>(tenant, company).Where(s => ids.Contains(s.ClaimId))
            .OrderByDescending(s => s.Revision).ToArrayAsync(ct);
        var history = steps.ToLookup(s => s.ClaimId, s =>
            new ClaimEvent(s.Revision, s.Action, s.Reason, s.Reference, s.Net, s.ActorId, s.OccurredAt));
        var postings = await receiving.Returned(tenant, company, claims.Select(c => c.PostingId).ToArray(), ct);
        var write = source.Place.Writable;
        var rights = new ClaimRights(write && actor.Can("purchasing.claims.edit"),
            write && actor.Can("purchasing.claims.return") && (!source.Stocked || actor.Can("inventory.stock.post")),
            write && actor.Can("purchasing.claims.credit"), write && actor.Can("purchasing.claims.approve"));
        var items = new List<ClaimItem>();
        decimal open = 0m;
        decimal returned = 0m;
        foreach (var claim in claims)
        {
            var events = history[claim.Id].ToArray();
            var delivery = events.SingleOrDefault(e => e.Action == "dispatch");
            var proof = delivery == null ? postings.GetValueOrDefault(claim.PostingId)
                : new ReturnProof(delivery.Reference!, null, delivery.Actor, delivery.RecordedAt);
            var current = events.FirstOrDefault();
            var status = ClaimRules.Status(proof != null, current?.Action);
            if (proof != null) returned += claim.Quantity;
            else if (status == "open") open += claim.Quantity;
            var review = status == "review" && rights.Approve && current?.Actor != actor.UserId;
            items.Add(new ClaimItem(claim.Id, Units(claim.Quantity), claim.Reason, claim.ActorId, claim.OccurredAt,
                status, proof, review, events));
        }
        return new(receipt.Id, Units(receipt.Quantity), Units(open), Units(returned),
            Units(receipt.Quantity - open - returned), source.Stocked, rights, items.ToArray());
    }
}
