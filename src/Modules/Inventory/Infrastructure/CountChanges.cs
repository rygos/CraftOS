using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.CountRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private async Task<CountStep?> CountRetry(ModuleActor actor, Guid company, Guid warehouse, Guid request,
        string action, string reason, CancellationToken ct)
    {
        if (request == Guid.Empty) throw Invalid();
        var prior = await Rows<CountStep>(actor.TenantId, company).SingleOrDefaultAsync(s => s.RequestId == request, ct);
        if (prior != null && (prior.ActorId != actor.UserId || prior.WarehouseId != warehouse ||
            prior.Action != action || prior.Reason != reason)) throw Conflict();
        return prior;
    }

    private async Task<CountFile> SaveCount(ModuleActor actor, CountStep step, CancellationToken ct)
    {
        db.Add(step);
        await db.SaveChangesAsync(ct);
        return await CountDetails(actor, step.CompanyId, step.WarehouseId, step.CountId, null, ct);
    }

    public Task<CountFile> Recount(Guid tenant, Guid company, Guid warehouse, Guid id, RepeatCount input,
        CancellationToken ct) =>
        Scope(tenant, company, "count", async actor =>
        {
            await CountSite(actor, company, warehouse, true, ct);
            var last = await LastCount(tenant, company, warehouse, id, ct);
            var reason = Text(input.Reason, 240);
            var value = Counted(input.Quantity, last.Serial);
            var prior = await CountRetry(actor, company, warehouse, input.RequestId, "recount", reason, ct);
            if (prior != null)
            {
                if (prior.CountId != id || prior.Revision - 1 != input.Revision ||
                    prior.Sequence != input.Sequence || prior.Counted != value) throw Conflict();
                return await CountDetails(actor, company, warehouse, id, null, ct);
            }
            if (Closed(last) || input.Revision != last.Revision) throw Conflict();
            var balance = await Current(tenant, company, last.AccountId, ct);
            var rule = await Tracking(tenant, company, balance.Article.VariantId, ct);
            if (balance.Sequence != input.Sequence || (rule?.Revision ?? 0) != last.Tracking) throw Conflict();
            var expected = await Expected(tenant, company, balance.Id, last.PlaceId, last.Serial, last.Batch, ct);
            return await SaveCount(actor, last with
            {
                Revision = last.Revision + 1, RequestId = input.RequestId, Sequence = balance.Sequence,
                Counted = value, Expected = expected, Action = "recount", Reason = reason, ActorId = actor.UserId,
                OccurredAt = Now
            }, ct);
        }, ct);

    public Task<CountFile> Review(Guid tenant, Guid company, Guid warehouse, Guid id, ReviewCount input,
        CancellationToken ct) =>
        Scope(tenant, company, "count-review", async actor =>
        {
            var site = await CountSite(actor, company, warehouse, true, ct);
            var last = await LastCount(tenant, company, warehouse, id, ct);
            var decision = input.Decision ?? throw Invalid();
            var reason = Text(input.Reason, 240);
            var prior = await CountRetry(actor, company, warehouse, input.RequestId, decision, reason, ct);
            if (prior != null)
            {
                if (prior.CountId != id || prior.Revision - 1 != input.Revision ||
                    decision is not ("approve" or "reject")) throw Conflict();
                return await CountDetails(actor, company, warehouse, id, null, ct);
            }
            if (Closed(last) || input.Revision != last.Revision) throw Conflict();
            var participated = await CountHistory(tenant, company, warehouse, id).AnyAsync(s => s.ActorId == actor.UserId, ct);
            var balance = await Current(tenant, company, last.AccountId, ct);
            var rule = await Tracking(tenant, company, balance.Article.VariantId, ct);
            CheckReview(decision, participated, last.Sequence != balance.Sequence || (rule?.Revision ?? 0) != last.Tracking);
            long? posting = decision == "approve"
                ? await AdjustCount(actor, company, site, balance, last, reason, ct) : null;
            return await SaveCount(actor, last with
            {
                Revision = last.Revision + 1, RequestId = input.RequestId, Action = decision, Reason = reason,
                Posting = posting, ActorId = actor.UserId, OccurredAt = Now
            }, ct);
        }, ct);

    private async Task<long> AdjustCount(ModuleActor actor, Guid company, Warehouse site, StockBalance balance,
        CountStep row, string reason, CancellationToken ct)
    {
        var delta = row.Counted - row.Expected;
        var reference = $"Inventur {row.CountId} · {reason}";
        var command = new PostStockEntry(Guid.NewGuid(), balance.Sequence, delta > 0 ? "in" : "out",
            Format(Math.Abs(delta)), reference, row.PlaceId, Serial: row.Serial, Batch: row.Batch, Unit: balance.Unit);
        var entry = await PlaceEntry(actor, company, balance, site, command, delta, reference, ct);
        entry = entry with
        {
            Serial = row.Serial, Batch = row.Batch, Digest = CountOrigin,
            OriginVariant = delta > 0 && row.Serial != null ? balance.Article.VariantId : null
        };
        if (delta < 0) entry = entry with { Layers = await Consume(entry, false, ct) };
        db.Add(entry);
        return entry.Sequence;
    }
}
