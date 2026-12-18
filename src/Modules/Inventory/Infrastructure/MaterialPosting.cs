using System.Security.Cryptography;
using System.Text.Json;
using CraftOS.Context;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.MovementRules;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    public async Task<StockBalance> Post(Guid tenant, Guid company, Guid id, PostStockEntry input, CancellationToken ct)
    {
        Shape(input);
        var order = input.Order == null ? null : await VerifyOrder(tenant, company, input.Order, ct);
        var quantity = Quantity(input.Quantity);
        var command = input with
        {
            Quantity = Format(quantity), Reason = Text(input.Reason), Serial = Label(input.Serial),
            Batch = Label(input.Batch), Unit = input.Unit == null ? null : Unit(input.Unit)
        };
        return await Scope(tenant, company, "post", async actor =>
        {
            var rights = Permissions(actor);
            if (input.SupplierId.HasValue && !Rights(actor).Consign || order != null && !rights.Orders ||
                input.Kind == "reverse" && !rights.Correct) throw Forbidden();
            var balance = await Current(tenant, company, id, ct);
            var warehouse = await Writable(tenant, company, actor, balance.Warehouse, ct);
            if (command.Unit != null && command.Unit != balance.Unit) throw Invalid();
            var digest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { actor.UserId, tenant, company, id, command })));
            var prior = await Rows<StockEntry>(tenant, company)
                .SingleOrDefaultAsync(m => m.RequestId == input.RequestId, ct);
            if (prior != null)
            {
                if (prior.Digest == null ? !LegacyRetry(prior, id, command) : prior.Digest != digest) throw Conflict();
                if (input.Target is { } retry)
                {
                    var receiver = await Current(tenant, company, retry.AccountId, ct);
                    await Writable(tenant, company, actor, receiver.Warehouse, ct);
                }
                return balance;
            }
            if (input.Sequence != balance.Sequence ||
                await Rows<MaterialHold>(tenant, company).AnyAsync(h => h.RequestId == input.RequestId, ct))
                throw Conflict();
            CheckLabels(await Tracking(tenant, company, balance.Article.VariantId, ct), command.Serial, command.Batch, quantity);
            if (warehouse == null)
            {
                if (input.PlaceId.HasValue || input.SupplierId.HasValue || input.Order != null ||
                    input.Kind is not ("in" or "out")) throw Invalid();
                var delta = Delta(command);
                if (Read(balance.Available) + delta < 0 || Read(balance.OnHand) + delta > Maximum) throw Conflict();
                db.Add(new StockEntry(tenant, company, id, balance.Sequence + 1, input.RequestId, delta,
                    command.Reason!, actor.UserId, Now, Digest: digest));
            }
            else if (command.Target != null)
                await Transfer(actor, company, balance, warehouse, command, digest, quantity, order, ct);
            else if (command.Kind == "reverse")
                await Reverse(actor, company, balance, warehouse, command, digest, quantity, order, ct);
            else
            {
                var delta = WarehouseRules.QuantityChange(command);
                var entry = await PlaceEntry(actor, company, balance, warehouse, command, delta, command.Reason!, ct);
                var shares = command.Kind == "out" ? await Consume(entry with { Serial = command.Serial, Batch = command.Batch }, false, ct) : null;
                db.Add(entry with
                {
                    Serial = command.Serial, Batch = command.Batch, Digest = digest, Layers = shares,
                    OriginVariant = command.Serial != null && command.Kind is "in" or "consign"
                        ? balance.Article.VariantId : null
                });
                if (order != null) LinkOrder(actor, company, id, entry.RequestId, order, entry.OccurredAt);
            }
            await db.SaveChangesAsync(ct);
            return await Current(tenant, company, id, ct);
        }, ct);
    }

    private static bool LegacyRetry(StockEntry prior, Guid id, PostStockEntry input) =>
        input.Kind is "in" or "out" or "consign" or "take" or "return" &&
        input.Order == null && input.Serial == null && input.Batch == null && input.Unit == null &&
        prior.AccountId == id && prior.Sequence - 1 == input.Sequence &&
        prior.Delta == WarehouseRules.QuantityChange(input) && prior.Reason == input.Reason &&
        prior.PlaceId == input.PlaceId && prior.SupplierId == input.SupplierId &&
        (prior.Kind ?? (prior.Delta > 0 ? "in" : "out")) == input.Kind;

    private async Task Transfer(ModuleActor actor, Guid company, StockBalance source, Warehouse warehouse,
        PostStockEntry input, string digest, decimal quantity, StockAssignment? order, CancellationToken ct)
    {
        var tenant = actor.TenantId;
        var target = input.Target!;
        var same = target.AccountId == source.Id;
        var destination = same ? source : await Current(tenant, company, target.AccountId, ct);
        var site = same ? warehouse : await Writable(tenant, company, actor, destination.Warehouse, ct) ?? throw Invalid();
        if (destination.Article.VariantId != source.Article.VariantId || destination.Unit != source.Unit ||
            input.PlaceId == null || input.Kind == "move" && target.PlaceId == input.PlaceId) throw Invalid();
        if (target.Sequence != destination.Sequence) throw Conflict();
        if (target.Refill is { } revisions)
            RefillRules.Check(source, warehouse.Kind, destination, site.Kind, revisions, quantity, input.Serial != null);
        var moving = input.Kind == "move";
        var arrival = await PlaceEntry(actor, company, destination, site, input with
        {
            PlaceId = target.PlaceId, Kind = "in", RequestId = moving ? Guid.CreateVersion7() : input.RequestId
        }, quantity, input.Reason!, ct, same && moving ? quantity : 0m);
        var next = arrival.Sequence + (same && moving ? 1 : 0);
        string layers;
        long sourceSequence;
        if (moving)
        {
            var departure = await PlaceEntry(actor, company, source, warehouse, input with { Kind = "out" },
                -quantity, input.Reason!, ct);
            sourceSequence = departure.Sequence;
            layers = await Consume(departure with { Serial = input.Serial, Batch = input.Batch }, false, ct);
            db.Add(departure with
            {
                Action = "move-out", Digest = digest, Serial = input.Serial, Batch = input.Batch, Layers = layers,
                RelatedAccount = destination.Id, RelatedSequence = next, OccurredAt = arrival.OccurredAt
            });
        }
        else
        {
            var prior = await Original(tenant, company, source.Id, input, order, ct);
            if (prior.Kind != "out" || prior.Layers == null || order == null) throw Invalid();
            var previous = await Returned(tenant, company, source.Id, prior.Sequence, ct);
            if (previous + quantity > -prior.Delta) throw Conflict();
            sourceSequence = prior.Sequence;
            layers = JsonSerializer.Serialize(ReturnShares(Decode(prior), previous, quantity));
            db.Add(new MaterialReturn(tenant, company, source.Id, sourceSequence, input.RequestId, quantity,
                actor.UserId, arrival.OccurredAt));
            LinkOrder(actor, company, destination.Id, input.RequestId, order, arrival.OccurredAt);
        }
        db.Add(arrival with
        {
            Sequence = next, Serial = input.Serial, Batch = input.Batch, Digest = moving ? "internal" : digest,
            Action = moving ? "move-in" : "rest", Layers = layers, RelatedAccount = source.Id,
            RelatedSequence = sourceSequence
        });
    }

    private async Task<StockEntry> Original(Guid tenant, Guid company, Guid id, PostStockEntry input,
        StockAssignment? order, CancellationToken ct)
    {
        var prior = await Rows<StockEntry>(tenant, company)
            .SingleOrDefaultAsync(e => e.AccountId == id && e.Sequence == input.Against, ct) ?? throw Missing();
        if (prior.Digest is GoodsOrigin or CountOrigin or ReturnOrigin || prior.Action != null || prior.Kind is not ("in" or "out") || prior.PlaceId != input.PlaceId ||
            prior.Serial != input.Serial || prior.Batch != input.Batch) throw Invalid();
        if (await Rows<StockEntry>(tenant, company).AnyAsync(e => e.AccountId == id &&
            e.RelatedSequence == prior.Sequence && e.Action == "reverse-out", ct)) throw Conflict();
        var assigned = await Rows<MaterialOrder>(tenant, company)
            .SingleOrDefaultAsync(o => o.AccountId == id && o.RequestId == prior.RequestId, ct);
        if ((assigned == null ? null : OrderInfo(assigned)) != order) throw Conflict();
        return prior;
    }

    private Task<decimal> Returned(Guid tenant, Guid company, Guid id, long sequence, CancellationToken ct) =>
        Rows<MaterialReturn>(tenant, company).Where(r => r.AccountId == id && r.Sequence == sequence)
            .SumAsync(r => r.Quantity, ct);

    private async Task Reverse(ModuleActor actor, Guid company, StockBalance stock, Warehouse warehouse,
        PostStockEntry input, string digest, decimal quantity, StockAssignment? order, CancellationToken ct)
    {
        if (input.Against != stock.Sequence) throw Conflict();
        var prior = await Original(actor.TenantId, company, stock.Id, input, order, ct);
        if (prior.Kind == "out" && !Permissions(actor).Orders) throw Forbidden();
        if (quantity != Math.Abs(prior.Delta) || await Returned(actor.TenantId, company, stock.Id, prior.Sequence, ct) > 0)
            throw Conflict();
        var outgoing = prior.Delta > 0;
        var correction = await PlaceEntry(actor, company, stock, warehouse,
            input with { Kind = outgoing ? "out" : "in" }, -prior.Delta, input.Reason!, ct);
        var layers = outgoing ? await Consume(correction with { Serial = input.Serial, Batch = input.Batch }, true, ct)
            : prior.Layers ?? await Consume(prior, false, ct);
        db.Add(correction with
        {
            Action = outgoing ? "reverse-in" : "reverse-out", Serial = input.Serial, Batch = input.Batch,
            RelatedAccount = stock.Id, RelatedSequence = prior.Sequence, Layers = layers, Digest = digest
        });
        if (order != null) LinkOrder(actor, company, stock.Id, input.RequestId, order, correction.OccurredAt);
    }
}
