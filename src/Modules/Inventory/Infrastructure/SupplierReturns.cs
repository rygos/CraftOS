using System.Text.Json;
using CraftOS.Inventory.Contracts.V1;
using Microsoft.EntityFrameworkCore;
using static CraftOS.Context.ModuleException;
using static CraftOS.Inventory.StockRules;

namespace CraftOS.Inventory.Infrastructure;

public sealed partial class StockBook
{
    private const string ReturnOrigin = "goods-return";

    public Task<ReturnPosting[]> Returned(Guid tenant, Guid company, Guid[] postingIds, CancellationToken ct) =>
        Scope(tenant, company, "read", async _ =>
            await Rows<StockEntry>(tenant, company).Where(e => postingIds.Contains(e.RequestId) && e.Digest == ReturnOrigin)
                .Select(e => new ReturnPosting(e.RequestId, e.Sequence, e.Reason, e.ActorId, e.OccurredAt))
                .ToArrayAsync(ct), ct);

    public Task SendBack(Guid tenant, Guid company, InboundReturn item, Func<Task> checkClaim, CancellationToken ct) =>
        Scope(tenant, company, "post", async actor =>
        {
            if (item.PostingId == Guid.Empty || item.SourceId == Guid.Empty || item.Quantity <= 0m) throw Invalid();
            var line = item.Line;
            var balance = await Current(tenant, company, item.AccountId, ct);
            if (balance.Article.ProductId != line.ProductId || balance.Article.VariantId != line.VariantId ||
                balance.Unit != line.Unit || line.AccountId != null && balance.Id != line.AccountId) throw Conflict();
            var site = await ReceivingSites(actor, company, line, true)
                .SingleOrDefaultAsync(w => w.Code == balance.Warehouse, ct) ?? throw Forbidden();
            var entries = Rows<StockEntry>(tenant, company);
            var source = await entries.SingleOrDefaultAsync(e => e.RequestId == item.SourceId && e.Digest == GoodsOrigin &&
                e.AccountId == balance.Id && e.PlaceId == item.PlaceId, ct) ?? throw Missing();
            if (item.Quantity > source.Delta || source.Serial != null && item.Quantity != 1m) throw Conflict();
            var reason = Text(item.Reference);
            var share = new ReceiptShare(balance.Id, source.Sequence, item.Quantity);
            var prior = await entries.SingleOrDefaultAsync(e => e.RequestId == item.PostingId, ct);
            if (prior != null)
            {
                if (prior.Digest != ReturnOrigin || prior.AccountId != balance.Id || prior.PlaceId != item.PlaceId ||
                    prior.Delta != -item.Quantity || prior.Reason != reason || prior.Serial != source.Serial ||
                    prior.Batch != source.Batch || !Decode(prior).SequenceEqual([share])) throw Conflict();
                return true;
            }
            await checkClaim();
            var command = new PostStockEntry(item.PostingId, balance.Sequence, "out", Format(item.Quantity), reason,
                item.PlaceId, Serial: source.Serial, Batch: source.Batch, Unit: line.Unit);
            var entry = await PlaceEntry(actor, company, balance, site, command, -item.Quantity, reason, ct);
            entry = entry with { Serial = source.Serial, Batch = source.Batch, Digest = ReturnOrigin };
            (await RemainingAt(entry, ct)).RemoveOrigin(share);
            db.Add(entry with { Layers = JsonSerializer.Serialize(new[] { share }) });
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
}
