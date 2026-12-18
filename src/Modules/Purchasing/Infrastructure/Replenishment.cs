using System.Text.Json;
using CraftOS.Purchasing.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Purchasing.PurchaseRules;
using static CraftOS.Purchasing.SupplierRules;

namespace CraftOS.Purchasing.Infrastructure;

public sealed partial class PurchaseOffice : IReplenishment
{
    private async Task<StockCover[]> Coverage(Guid tenant, Guid company, Guid[] variants, CancellationToken ct)
    {
        if (variants.Length == 0) return [];
        var origins = Rows<PurchaseOrigin>(tenant, company);
        var steps = Rows<PurchaseStep>(tenant, company);
        var active = from d in Rows<PurchaseDemand>(tenant, company)
                     where d.Warehouse != null && d.VariantId != null && variants.Contains(d.VariantId.Value)
                     join o in origins on d.Id equals o.DemandId into orders
                     from order in orders.DefaultIfEmpty()
                     let status = steps.Where(s => s.OrderId == order.OrderId).OrderByDescending(s => s.Sequence)
                         .Select(s => s.Status).FirstOrDefault()
                     where status != "declined"
                     select new { d.Id, d.VariantId, d.Warehouse, d.Unit, d.Quantity, Status = status };
        var rows = await active.ToArrayAsync(ct);
        var demands = rows.Where(r => r.Status is "sent" or "confirmed").Select(r => r.Id).ToArray();
        var accepted = Rows<GoodsDecision>(tenant, company).Where(v => v.Status == "accepted");
        var receipts = await CountedReceipts(tenant, company).Where(r => demands.Contains(r.DemandId))
            .Select(r => new { r.DemandId, r.PostingId, r.Quantity, Accepted = accepted.Any(v => v.ReceiptId == r.Id) })
            .ToArrayAsync(ct);
        var posted = await receiving.Posted(tenant, company,
            receipts.Where(r => r.Accepted).Select(r => r.PostingId).ToArray(), ct);
        var arrived = receipts.Where(r => !r.Accepted || posted.ContainsKey(r.PostingId))
            .GroupBy(r => r.DemandId).ToDictionary(g => g.Key, g => g.Sum(r => r.Quantity));
        return rows.GroupBy(r => new { r.VariantId, r.Warehouse, r.Unit })
            .Select(g => new StockCover(g.Key.VariantId!.Value, g.Key.Warehouse!, g.Key.Unit!,
                g.Where(r => r.Status is "sent" or "confirmed").Sum(r => r.Quantity - arrived.GetValueOrDefault(r.Id)),
                g.Where(r => r.Status is not ("sent" or "confirmed")).Sum(r => r.Quantity))).ToArray();
    }

    Task<PurchasePage<RestockProposal>> IReplenishment.List(Guid tenant, Guid company, string? warehouse,
        Guid? after, CancellationToken ct) =>
        Scope(tenant, company, "replenish", async _ =>
        {
            var page = await planner.List(tenant, company, warehouse, after, ct);
            var variants = page.Items.Select(p => p.VariantId).Distinct().ToArray();
            var cover = await Coverage(tenant, company, variants, ct);
            return new PurchasePage<RestockProposal>(page.Items.Select(p => planner.Advise(p, cover)).ToArray(), page.Next);
        }, ct);

    private async Task<RestockProposal> Proposal(Guid tenant, Guid company, Guid id, CancellationToken ct)
    {
        var point = await planner.Read(tenant, company, id, ct);
        return planner.Advise(point, await Coverage(tenant, company, [point.VariantId], ct));
    }

    Task<RestockProposal> IReplenishment.Read(Guid tenant, Guid company, Guid id, CancellationToken ct) =>
        Scope(tenant, company, "replenish", _ => Proposal(tenant, company, id, ct), ct);

    public async Task<DemandReceipt> Take(Guid tenant, Guid company, Guid id, TakeProposal input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.SupplierId == Guid.Empty || input.Policy < 1 || input.Sequence < 0)
            throw Invalid();
        var price = Money(input.UnitNet);
        var quantity = Quantity(input.Quantity);
        var code = Number(input.SupplierItem);
        var neededBy = Date(input.NeededBy);
        var supplier = await Scope(tenant, company, "prepare", actor =>
        {
            if (!actor.Can("inventory.stock.read")) throw Forbidden();
            return SupplierAt(tenant, input.SupplierId, false, ct);
        }, ct);
        var product = await articles.Find(tenant, supplier.Number, code, ct);
        return await Scope(tenant, company, "demand", async actor =>
        {
            if (!actor.Can("inventory.stock.read")) throw Forbidden();
            var stored = await Rows<PurchaseDemand>(tenant, company)
                .SingleOrDefaultAsync(d => d.RequestId == input.RequestId, ct);
            if (stored != null)
            {
                var old = Decode<DemandLine>(stored.Content);
                var from = old.StockSource;
                if (from is null || from.Id != id || from.Policy != input.Policy || from.Sequence != input.Sequence ||
                    old.SupplierId != supplier.Id || old.Article.SupplierItem != code || old.UnitNet != price ||
                    old.Quantity != quantity || old.NeededBy != neededBy) throw Conflict();
                await planner.Read(tenant, company, id, ct);
                var origin = await Rows<PurchaseOrigin>(tenant, company).SingleOrDefaultAsync(o => o.DemandId == old.Id, ct);
                return new DemandReceipt(old, origin?.OrderId);
            }
            var advice = await Proposal(tenant, company, id, ct);
            var point = advice.Stock;
            if (point.Policy != input.Policy || point.Sequence != input.Sequence || advice.Status != "needed" ||
                advice.Suggested != quantity) throw Conflict();
            if (product.Id != point.ProductId) throw Invalid();
            var article = Article(product, point.VariantId);
            LineNet(quantity, price, null);
            if (supplier != await SupplierAt(tenant, supplier.Id, true, ct)) throw Conflict();
            var demand = new DemandLine(Guid.CreateVersion7(), input.RequestId, supplier.Id, supplier.Number,
                supplier.Name, article, quantity, point.Unit, price, neededBy, point.Warehouse, null, null, null,
                actor.UserId, Now, new StockOrigin(id, point.Policy, point.Sequence));
            db.Add(new PurchaseDemand(tenant, company, demand.Id, input.RequestId, supplier.Id, null,
                JsonSerializer.Serialize(demand), actor.UserId, demand.RecordedAt));
            await db.SaveChangesAsync(ct);
            return new DemandReceipt(demand, null);
        }, ct);
    }
}
