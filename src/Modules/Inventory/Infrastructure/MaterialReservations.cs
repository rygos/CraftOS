using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    public async Task<HeldStock> Reserve(Guid tenant, Guid company, Guid id, ReserveQuantity input, CancellationToken ct)
    {
        var order = await VerifyOrder(tenant, company, input.Order, ct);
        if (input.RequestId == Guid.Empty || input.PlaceId == Guid.Empty) throw Invalid();
        var quantity = Quantity(input.Quantity);
        var reason = Text(input.Reason);
        var serial = Label(input.Serial);
        var batch = Label(input.Batch);
        return await Scope(tenant, company, "reserve", async actor =>
        {
            var balance = await Current(tenant, company, id, ct);
            var warehouse = await Writable(tenant, company, actor, balance.Warehouse, ct) ?? throw Invalid();
            var holds = Rows<MaterialHold>(tenant, company);
            var retry = await holds.SingleOrDefaultAsync(h => h.RequestId == input.RequestId, ct);
            if (retry != null)
            {
                if (retry.AccountId != id || retry.Action != "reserve" || retry.ActorId != actor.UserId ||
                    retry.PlaceId != input.PlaceId || retry.Serial != serial || retry.Batch != batch ||
                    retry.Delta != quantity || retry.Reason != reason) throw Conflict();
                return await Held(tenant, company, id, retry.ReservationId, order, ct);
            }
            await ExcludeMovement(tenant, company, input.RequestId, ct);
            CheckLabels(await Tracking(tenant, company, balance.Article.VariantId, ct), serial, batch, quantity);
            var place = (await Places(tenant, company, warehouse.Id, ct)).SingleOrDefault(p => p.Id == input.PlaceId)
                ?? throw Invalid();
            await CheckTagBalance(balance, place, new PostStockEntry(input.RequestId, balance.Sequence, "out",
                input.Quantity, reason, place.Id, Serial: serial, Batch: batch), -quantity, tenant, company, ct);
            var hold = new MaterialHold(tenant, company, id, Guid.CreateVersion7(), 1, input.RequestId, place.Id,
                serial, batch, quantity, "reserve", reason, actor.UserId, Now);
            db.Add(hold);
            LinkOrder(actor, company, id, input.RequestId, order, hold.OccurredAt);
            await db.SaveChangesAsync(ct);
            return new HeldStock(hold.ReservationId, 1, place.Id, order, Format(quantity), serial, batch);
        }, ct);
    }

    private async Task ExcludeMovement(Guid tenant, Guid company, Guid request, CancellationToken ct)
    {
        if (await Rows<StockEntry>(tenant, company).AnyAsync(e => e.RequestId == request, ct)) throw Conflict();
    }

    private async Task<HeldStock> Held(Guid tenant, Guid company, Guid id, Guid reservation,
        StockAssignment order, CancellationToken ct)
    {
        var history = Rows<MaterialHold>(tenant, company).Where(h => h.AccountId == id && h.ReservationId == reservation);
        var start = await history.SingleOrDefaultAsync(h => h.Revision == 1, ct) ?? throw Missing();
        var link = await Rows<MaterialOrder>(tenant, company)
            .SingleOrDefaultAsync(o => o.AccountId == id && o.RequestId == start.RequestId, ct);
        if (link == null || OrderInfo(link) != order) throw Conflict();
        var last = await history.MaxAsync(h => h.Revision, ct);
        var quantity = await history.SumAsync(h => h.Delta, ct);
        return new(reservation, last, start.PlaceId, order, Format(quantity), start.Serial, start.Batch);
    }

    public async Task<HeldStock> Release(Guid tenant, Guid company, Guid id, Guid reservation, ReleaseQuantity input,
        CancellationToken ct)
    {
        var order = await VerifyOrder(tenant, company, input.Order, ct);
        var quantity = Quantity(input.Quantity);
        var reason = Text(input.Reason);
        if (input.RequestId == Guid.Empty || input.Revision < 1) throw Invalid();
        return await Scope(tenant, company, "reserve", async actor =>
        {
            var stock = await Current(tenant, company, id, ct);
            await Writable(tenant, company, actor, stock.Warehouse, ct);
            var current = await Held(tenant, company, id, reservation, order, ct);
            var prior = await Rows<MaterialHold>(tenant, company)
                .SingleOrDefaultAsync(h => h.RequestId == input.RequestId, ct);
            if (prior != null)
            {
                if (prior.ReservationId != reservation || prior.Revision != input.Revision + 1 ||
                    prior.Action != "release" || prior.ActorId != actor.UserId ||
                    prior.Reason != reason || prior.Delta != -quantity) throw Conflict();
                return current;
            }
            await ExcludeMovement(tenant, company, input.RequestId, ct);
            WarehouseRules.CheckRevision(input.Revision, current.Revision);
            if (quantity > Read(current.Quantity) || current.Serial != null && quantity != 1) throw Conflict();
            db.Add(new MaterialHold(tenant, company, id, reservation, current.Revision + 1, input.RequestId,
                current.PlaceId, current.Serial, current.Batch, -quantity, "release", reason, actor.UserId, Now));
            await db.SaveChangesAsync(ct);
            return current with { Revision = current.Revision + 1, Quantity = Format(Read(current.Quantity) - quantity) };
        }, ct);
    }
}
