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
            return await Held(tenant, company, id, hold.ReservationId, order, ct);
        }, ct);
    }

    private async Task ExcludeMovement(Guid tenant, Guid company, Guid request, CancellationToken ct)
    {
        if (await Rows<StockEntry>(tenant, company).AnyAsync(e => e.RequestId == request, ct)) throw Conflict();
    }

    public Task<HeldStock> Release(Guid tenant, Guid company, Guid id, Guid reservation, ReleaseQuantity input,
        CancellationToken ct) => Pick(tenant, company, id, reservation, "release",
            new PickQuantity(input.RequestId, input.Revision, Guid.Empty, input.Order, input.Quantity, input.Reason), ct);

    public async Task<HeldStock> Pick(Guid tenant, Guid company, Guid id, Guid reservation, string action,
        PickQuantity input, CancellationToken ct)
    {
        var issue = action == "issue";
        if (input.RequestId == Guid.Empty || input.Revision < 1 || issue != input.Sequence.HasValue ||
            input.Sequence is < 0 || (action == "release") != (input.PlaceId == Guid.Empty)) throw Invalid();
        var order = await VerifyOrder(tenant, company, input.Order, ct);
        var quantity = Quantity(input.Quantity);
        var reason = Text(input.Reason);
        return await Scope(tenant, company, issue ? "post" : "reserve", async actor =>
        {
            if (!Permissions(actor).Reserve) throw Forbidden();
            var stock = await Current(tenant, company, id, ct);
            var warehouse = await Writable(tenant, company, actor, stock.Warehouse, ct) ?? throw Invalid();
            var current = await Held(tenant, company, id, reservation, order, ct);
            if (action != "release" && current.PlaceId != input.PlaceId) throw Conflict();
            var prior = await Rows<MaterialHold>(tenant, company)
                .SingleOrDefaultAsync(h => h.RequestId == input.RequestId, ct);
            if (prior != null)
            {
                if (prior.ReservationId != reservation || prior.Revision - 1 != input.Revision ||
                    prior.Action != action || prior.ActorId != actor.UserId || prior.Reason != reason ||
                    Math.Abs(prior.Delta == 0 ? prior.PickedDelta : prior.Delta) != quantity) throw Conflict();
                if (issue && !await Rows<StockEntry>(tenant, company).AnyAsync(e => e.AccountId == id &&
                    e.RequestId == input.RequestId && e.Sequence - 1 == input.Sequence, ct)) throw Conflict();
                return current;
            }
            await ExcludeMovement(tenant, company, input.RequestId, ct);
            WarehouseRules.CheckRevision(input.Revision, current.Revision);
            if (issue && input.Sequence != stock.Sequence) throw Conflict();
            var (held, picked) = ReservationRules.Change(current, action, quantity);
            db.Add(new MaterialHold(tenant, company, id, reservation, current.Revision + 1, input.RequestId,
                current.PlaceId, current.Serial, current.Batch, held, action, reason, actor.UserId, Now, picked));
            await db.SaveChangesAsync(ct);
            if (issue)
            {
                var balance = await Current(tenant, company, id, ct);
                var command = new PostStockEntry(input.RequestId, balance.Sequence, "out", Format(quantity), reason,
                    current.PlaceId, Serial: current.Serial, Batch: current.Batch, Order: input.Order);
                var entry = await PlaceEntry(actor, company, balance, warehouse, command, -quantity, reason, ct);
                var tagged = entry with { Serial = current.Serial, Batch = current.Batch, Digest = "reservation" };
                db.Add(tagged with { Layers = await Consume(tagged, false, ct) });
                LinkOrder(actor, company, id, input.RequestId, order, entry.OccurredAt);
                await db.SaveChangesAsync(ct);
            }
            return await Held(tenant, company, id, reservation, order, ct);
        }, ct);
    }
}
