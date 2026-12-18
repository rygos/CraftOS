using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice
{
    private Task CheckDispatch(Guid tenant, Guid company, SupplierClaim claim, CancellationToken ct) =>
        Scope(tenant, company, "claim-guard", async _ =>
        {
            if (await Rows<ClaimStep>(tenant, company).AnyAsync(s => s.ClaimId == claim.Id, ct))
                throw Conflict();
            return true;
        }, ct);

    public async Task<ClaimSheet> Dispatch(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        Guid claimId, ShipClaim input, CancellationToken ct)
    {
        var reference = Number(input.Reference);
        var transfer = await Scope(tenant, company, "claim-return", async actor =>
        {
            var source = await SourceFor(actor, company, orderId, demandId, receiptId, true, ct);
            var claim = await ClaimAt(tenant, company, receiptId, claimId, ct);
            if (source.Stocked)
            {
                if (!actor.Can("inventory.stock.post")) throw Forbidden();
            }
            else
            {
                var first = await Rows<ClaimStep>(tenant, company)
                    .SingleOrDefaultAsync(s => s.ClaimId == claimId && s.Revision == 1, ct);
                if (first != null)
                {
                    if (first.Action != "dispatch" || first.Reference != reference) throw Conflict();
                }
                else
                {
                    db.Add(new ClaimStep(tenant, company, claimId, 1, Guid.NewGuid(), claim.SupplierId,
                        "dispatch", "Rücksendung ohne Lagerabgang", reference, null, actor.UserId, Now));
                    await db.SaveChangesAsync(ct);
                }
            }
            return (Source: source, Claim: claim);
        }, ct);
        if (transfer.Source.Stocked)
        {
            var receipt = transfer.Source.Receipt;
            var order = transfer.Source.Shipment;
            var claim = transfer.Claim;
            var reason = $"Retoure {reference} · {order.Order.Number} · {receipt.Slip}/{receipt.SlipLine} · {claim.Id}";
            await receiving.SendBack(tenant, company, order.Demand, receipt.AccountId!.Value, receipt.PlaceId,
                receipt.PostingId, claim.PostingId, claim.Quantity, reason,
                () => CheckDispatch(tenant, company, claim, ct), ct);
        }
        return await Claims(tenant, company, orderId, demandId, receiptId, ct);
    }
}
