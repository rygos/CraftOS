using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    public async Task<StockBalance> Open(Guid tenant, Guid company, StartStock input, CancellationToken ct)
    {
        await Scope(tenant, company, "prepare", _ => Task.FromResult(true), ct);
        if (input.RequestId == Guid.Empty || input.Levels is not { Revision: 0 } limits) throw Invalid();
        var code = Number(input.Warehouse);
        var unit = Unit(input.Unit);
        var (min, reorder, target) = Thresholds(limits);
        var reason = Text(limits.Reason);
        var item = await articles.Select(tenant, input.ProductId, input.VariantId, ct);
        return await Scope(tenant, company, "open", async actor =>
        {
            await Writable(tenant, company, actor, code, ct);
            var existing = await Rows<StockAccount>(tenant, company)
                .SingleOrDefaultAsync(a => a.RequestId == input.RequestId, ct);
            if (existing != null)
            {
                var policy = await Rows<StockPolicy>(tenant, company)
                    .SingleAsync(p => p.AccountId == existing.Id && p.Revision == 1, ct);
                if (existing.Warehouse != code || existing.VariantId != item.VariantId || existing.Unit != unit ||
                    policy.Minimum != min || policy.Reorder != reorder || policy.Target != target ||
                    policy.Enabled != limits.Enabled || policy.Reason != reason) throw Conflict();
                return await Current(tenant, company, existing.Id, ct);
            }
            var account = new StockAccount(tenant, company, Guid.CreateVersion7(), input.RequestId, code,
                item.ProductId, item.VariantId, item.Number, item.Name, item.Variant, unit, actor.UserId, Now);
            db.Add(account);
            db.Add(new StockPolicy(tenant, company, account.Id, 1, min, reorder, target, limits.Enabled, reason,
                actor.UserId, account.OccurredAt));
            await db.SaveChangesAsync(ct);
            return await Current(tenant, company, account.Id, ct);
        }, ct);
    }

    public Task<StockBalance> Change(Guid tenant, Guid company, Guid id, SetLevels input, CancellationToken ct) =>
        Scope(tenant, company, "change", async actor =>
        {
            var (min, reorder, target) = Thresholds(input);
            var balance = await Current(tenant, company, id, ct);
            await Writable(tenant, company, actor, balance.Warehouse, ct);
            var current = balance.Limits;
            if (current.Revision != input.Revision) throw Conflict();
            if (Format(min) == current.Minimum && Format(reorder) == current.Reorder &&
                Format(target) == current.Target && input.Enabled == current.Enabled) throw Invalid();
            db.Add(new StockPolicy(tenant, company, id, current.Revision + 1, min, reorder, target, input.Enabled,
                Text(input.Reason), actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return await Current(tenant, company, id, ct);
        }, ct);

    public Task<StockBalance> Post(Guid tenant, Guid company, Guid id, PostStockEntry input, CancellationToken ct) =>
        Scope(tenant, company, "post", async actor =>
        {
            var change = WarehouseRules.QuantityChange(input);
            if (input.SupplierId.HasValue && !Rights(actor).Consign) throw Forbidden();
            var reason = Text(input.Reason);
            var balance = await Current(tenant, company, id, ct);
            var warehouse = await Writable(tenant, company, actor, balance.Warehouse, ct);
            var existing = await Rows<StockEntry>(tenant, company)
                .SingleOrDefaultAsync(m => m.RequestId == input.RequestId, ct);
            if (existing != null)
            {
                if (existing.AccountId != id || existing.Sequence - 1 != input.Sequence ||
                    existing.Delta != change || existing.Reason != reason || existing.PlaceId != input.PlaceId ||
                    existing.SupplierId != input.SupplierId || (existing.Kind ?? (change > 0 ? "in" : "out")) != input.Kind)
                    throw Conflict();
                return balance;
            }
            if (input.Sequence != balance.Sequence) throw Conflict();
            if (warehouse != null)
                db.Add(await PlaceEntry(actor, company, balance, warehouse, input, change, reason, ct));
            else
            {
                if (input.PlaceId.HasValue || input.SupplierId.HasValue) throw Invalid();
                if (Read(balance.Available) + change < 0 || Read(balance.OnHand) + change > Maximum) throw Conflict();
                db.Add(new StockEntry(tenant, company, id, balance.Sequence + 1, input.RequestId, change,
                    reason, actor.UserId, Now));
            }
            await db.SaveChangesAsync(ct);
            return await Current(tenant, company, id, ct);
        }, ct);
}
