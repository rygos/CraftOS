using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook : IMaterialJournal
{
    private static TraceRights Permissions(ModuleActor actor)
    {
        var orders = actor.Can("projects.orders.read") && actor.Can("crm.customers.read");
        var value = actor.Can("inventory.valuation.read");
        return new(orders, actor.Can("inventory.stock.correct") && actor.Can("inventory.stock.post"),
            value, value && actor.Can("inventory.valuation.edit"), orders && actor.Can("inventory.stock.reserve"));
    }

    private static TrackingInfo Tracking(TrackingRule rule) =>
        new(rule.Revision, rule.Serial, rule.Batch, rule.Reason, rule.ActorId, rule.OccurredAt);

    private async Task<TrackingInfo?> Tracking(Guid tenant, Guid company, Guid variant, CancellationToken ct)
    {
        var current = await Rows<TrackingRule>(tenant, company).Where(r => r.VariantId == variant)
            .OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        return current == null ? null : Tracking(current);
    }

    private async Task<bool> IsUnused(Guid tenant, Guid company, Guid variant, CancellationToken ct) =>
        !await Rows<StockAccount>(tenant, company).Where(a => a.VariantId == variant)
            .Join(Rows<StockEntry>(tenant, company), a => a.Id, e => e.AccountId, (a, e) => e)
            .AnyAsync(ct);

    public Task<TrackingInfo> Track(Guid tenant, Guid company, Guid id, SetTracking input, CancellationToken ct) =>
        Scope(tenant, company, "manage", async actor =>
        {
            var balance = await Current(tenant, company, id, ct);
            if (await Writable(tenant, company, actor, balance.Warehouse, ct) == null) throw Invalid();
            var variant = balance.Article.VariantId;
            var prior = await Tracking(tenant, company, variant, ct);
            WarehouseRules.CheckRevision(input.Revision, prior?.Revision ?? 0);
            if ((prior?.Batch ?? false) == input.Batch && (prior?.Serial ?? false) == input.Serial) throw Invalid();
            if (!await IsUnused(tenant, company, variant, ct)) throw Conflict();
            var row = new TrackingRule(tenant, company, variant, input.Revision + 1, input.Serial, input.Batch,
                Text(input.Reason), actor.UserId, Now);
            db.Add(row);
            await db.SaveChangesAsync(ct);
            return Tracking(row);
        }, ct);

    private async Task<StockAssignment> VerifyOrder(Guid tenant, Guid company, MovementOrder? order, CancellationToken ct)
    {
        if (order == null || order.CustomerId == Guid.Empty || order.OrderId == Guid.Empty) throw Invalid();
        await gate.WithActor(tenant, actor =>
        {
            if (!Allowed(actor, company, "read") || !Permissions(actor).Orders) throw Forbidden();
            return Task.FromResult(true);
        }, ct);
        return await sources.Order(tenant, company, order, ct);
    }

    private static StockAssignment OrderInfo(MaterialOrder order) =>
        new(order.CustomerId, order.OrderId, order.Number);

    private void LinkOrder(ModuleActor actor, Guid company, Guid account, Guid request, StockAssignment order, DateTime at)
    {
        if (!Permissions(actor).Orders) throw Forbidden();
        db.Add(new MaterialOrder(actor.TenantId, company, account, request, order.CustomerId, order.OrderId,
            order.Number, actor.UserId, at));
    }


    private async Task<LabelStock[]> Labels(Guid tenant, Guid company, Guid id, Guid first,
        bool suppliers, CancellationToken ct)
    {
        var stock = Rows<StockEntry>(tenant, company).Where(e => e.AccountId == id);
        var own = await stock.Where(e => e.Kind != "return" && e.Kind != "consign")
            .GroupBy(e => new { Place = e.PlaceId ?? first, e.Serial, e.Batch })
            .Select(g => new { g.Key.Place, g.Key.Serial, g.Key.Batch, Total = g.Sum(e => e.Delta) })
            .Where(s => s.Total > 0m).ToArrayAsync(ct);
        var holds = (await Rows<MaterialHold>(tenant, company).Where(e => e.AccountId == id)
            .GroupBy(e => new { e.PlaceId, e.Serial, e.Batch })
            .Select(g => new { g.Key.PlaceId, g.Key.Serial, g.Key.Batch, Held = g.Sum(e => e.Delta) })
            .ToArrayAsync(ct)).ToDictionary(h => (h.PlaceId, h.Serial, h.Batch), h => h.Held);
        var labels = own.Select(s => new LabelStock(s.Place, s.Serial, s.Batch, null, Format(s.Total),
            Format(s.Total - holds.GetValueOrDefault((s.Place, s.Serial, s.Batch))))).ToList();
        if (suppliers)
        {
            var foreign = await stock.Where(e => e.SupplierId != null)
                .GroupBy(e => new { Place = e.PlaceId ?? first, e.Serial, e.Batch, e.SupplierId })
                .Select(g => new { g.Key.Place, g.Key.Serial, g.Key.Batch, g.Key.SupplierId,
                    Total = g.Sum(e => e.Kind == "take" ? -e.Delta : e.Delta) })
                .Where(s => s.Total > 0m).ToArrayAsync(ct);
            labels.AddRange(foreign.Select(s => new LabelStock(s.Place, s.Serial, s.Batch, s.SupplierId,
                Format(s.Total), Format(s.Total))));
        }
        return labels.OrderBy(l => l.Batch).ThenBy(l => l.Serial).ToArray();
    }

    private async Task CheckTagBalance(StockBalance stock, StoragePlace place, PostStockEntry input, decimal delta,
        Guid tenant, Guid company, CancellationToken ct)
    {
        var rows = Rows<StockEntry>(tenant, company).Where(e => e.AccountId == stock.Id &&
            (e.PlaceId == place.Id || place.Initial && e.PlaceId == null)
            && e.Serial == input.Serial && e.Batch == input.Batch);
        if (input.Kind == "out")
        {
            var own = await rows.Where(e => e.Kind != "return" && e.Kind != "consign").SumAsync(e => e.Delta, ct);
            var held = await Rows<MaterialHold>(tenant, company).Where(h => h.AccountId == stock.Id &&
                h.PlaceId == place.Id && h.Serial == input.Serial && h.Batch == input.Batch).SumAsync(h => h.Delta, ct);
            if (own + delta < held) throw Conflict();
        }
        else if (input.Kind is "take" or "return")
        {
            var consigned = await rows.Where(e => e.SupplierId == input.SupplierId)
                .SumAsync(e => e.Kind == "take" ? -e.Delta : e.Delta, ct);
            if (consigned < Math.Abs(delta)) throw Conflict();
        }
    }
}
