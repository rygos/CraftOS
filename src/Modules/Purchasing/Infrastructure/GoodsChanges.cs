using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.GoodsRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice
{
    private async Task<decimal> Remaining(Guid tenant, Guid company, DemandLine demand, CancellationToken ct) =>
        Amount(demand.Quantity) - await CountedReceipts(tenant, company)
            .Where(r => r.DemandId == demand.Id).SumAsync(r => r.Quantity, ct);

    public Task<DeliveryFile> Promise(Guid tenant, Guid company, Guid orderId, Guid demandId, SetDeliveryDate input,
        CancellationToken ct) =>
        Scope(tenant, company, "promise", async actor =>
        {
            var shipment = await ShipmentFor(actor, company, orderId, demandId, ct);
            if (Date(input.ExpectedOn) < shipment.Ordered) throw Invalid();
            var last = await Rows<DeliveryPromise>(tenant, company).Where(p => p.DemandId == demandId)
                .OrderByDescending(p => p.Revision).FirstOrDefaultAsync(ct);
            if ((last?.Revision ?? 0) != input.Revision || await Remaining(tenant, company, shipment.Demand, ct) <= 0m)
                throw Conflict();
            if ((last?.ExpectedOn ?? shipment.Demand.NeededBy) == input.ExpectedOn) throw Invalid();
            db.Add(new DeliveryPromise(tenant, company, orderId, demandId, input.Revision + 1, input.ExpectedOn,
                Text(input.Reason, 300), actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Describe(actor, shipment, ct);
        }, ct);

    public Task<DeliveryFile> Receive(Guid tenant, Guid company, Guid orderId, Guid demandId, ReceiveGoods input,
        CancellationToken ct) =>
        Scope(tenant, company, "receive", async actor =>
        {
            var shipment = await ShipmentFor(actor, company, orderId, demandId, ct);
            CheckReceipt(input, shipment.Ordered, BusinessDay(Now));
            var place = shipment.Target(input.PlaceId);
            var amount = Amount(input.Quantity);
            var slip = Number(input.Slip);
            var note = PurchaseRules.Note(input.Note);
            var supplier = shipment.Demand.SupplierId;
            var rows = Rows<GoodsReceipt>(tenant, company);
            var retry = await rows.SingleOrDefaultAsync(r => r.RequestId == input.RequestId, ct);
            if (retry != null)
            {
                if (retry.OrderId != orderId || retry.DemandId != demandId || retry.ActorId != actor.UserId ||
                    retry.PlaceId != place.PlaceId || retry.Slip != slip || retry.SlipLine != input.SlipLine ||
                    retry.Quantity != amount || retry.ArrivedOn != input.ArrivedOn || retry.Note != note) throw Conflict();
                return await Describe(actor, shipment, ct);
            }
            if (await rows.AnyAsync(r => r.SupplierId == supplier && r.Slip == slip && r.SlipLine == input.SlipLine, ct))
                throw Conflict();
            CheckAmount(await Remaining(tenant, company, shipment.Demand, ct), amount, place.Serial);
            db.Add(new GoodsReceipt(tenant, company, Guid.CreateVersion7(), input.RequestId, supplier, orderId, demandId,
                Guid.NewGuid(), place.AccountId, place.PlaceId, amount, input.ArrivedOn, slip, input.SlipLine, note,
                actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Describe(actor, shipment, ct);
        }, ct);

    private async Task<(GoodsReceipt Receipt, GoodsDecision? Last)> ReceiptFor(Shipment shipment,
        Guid tenant, Guid receiptId, long revision, CancellationToken ct)
    {
        var company = shipment.Order.CompanyId;
        var receipt = await Rows<GoodsReceipt>(tenant, company).SingleOrDefaultAsync(r => r.Id == receiptId &&
            r.OrderId == shipment.Order.Id && r.DemandId == shipment.Demand.Id, ct) ?? throw Missing();
        var place = shipment.Target(receipt.PlaceId);
        if (place.AccountId != receipt.AccountId) throw Conflict();
        var last = await Rows<GoodsDecision>(tenant, company).Where(v => v.ReceiptId == receiptId)
            .OrderByDescending(v => v.Revision).FirstOrDefaultAsync(ct);
        if ((last?.Revision ?? 0) != revision) throw Conflict();
        return (receipt, last);
    }

    public Task<DeliveryFile> Inspect(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        InspectGoods input, CancellationToken ct) =>
        Scope(tenant, company, "inspect", async actor =>
        {
            var shipment = await ShipmentFor(actor, company, orderId, demandId, ct);
            var (_, last) = await ReceiptFor(shipment, tenant, receiptId, input.Revision, ct);
            db.Add(new GoodsDecision(tenant, company, receiptId, input.Revision + 1,
                Verdict(last?.Status, input.Decision), Text(input.Reason, 300), actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Describe(actor, shipment, ct);
        }, ct);

    public async Task<DeliveryFile> Book(Guid tenant, Guid company, Guid orderId, Guid demandId, Guid receiptId,
        AcceptStock input, CancellationToken ct)
    {
        var transfer = await Scope(tenant, company, "book", async actor =>
        {
            var shipment = await ShipmentFor(actor, company, orderId, demandId, ct);
            var (receipt, last) = await ReceiptFor(shipment, tenant, receiptId, input.Revision, ct);
            if (last?.Status != "accepted" || receipt.AccountId is not Guid account) throw Conflict();
            return new { shipment.Demand, Account = account, Receipt = receipt, shipment.Order.Number };
        }, ct);
        var lot = transfer.Receipt;
        var reference = $"Wareneingang {transfer.Number} · {lot.Slip}/{lot.SlipLine}";
        await receiving.Book(tenant, company, transfer.Demand, transfer.Account, lot.PlaceId, lot.PostingId,
            lot.Quantity, reference, input, ct);
        return await Delivery(tenant, company, orderId, demandId, ct);
    }
}
