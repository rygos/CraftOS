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
    private static ReceiptShare[] Decode(StockEntry entry)
    {
        if (entry.Layers == null) throw Unavailable();
        var layers = JsonSerializer.Deserialize<ReceiptShare[]>(entry.Layers) ?? throw Unavailable();
        return layers.Sum(l => l.Quantity) == Math.Abs(entry.Delta) ? layers : throw Unavailable();
    }

    private static ReceiptQueue Receipts(IEnumerable<StockEntry> entries)
    {
        var queue = new ReceiptQueue();
        foreach (var e in entries)
        {
            if (e.Kind is "consign" or "return") continue;
            if (e.Delta > 0)
                queue.Add(e.Layers == null ? [new ReceiptShare(e.AccountId, e.Sequence, e.Delta)] : Decode(e));
            else if (e.Digest == ReturnOrigin)
            {
                foreach (var share in Decode(e)) queue.RemoveOrigin(share);
            }
            else
                queue.Remove(-e.Delta, e.Action == "reverse-in");
        }
        return queue;
    }

    private async Task<ReceiptQueue> RemainingAt(StockEntry entry, CancellationToken ct)
    {
        var initial = await Rows<StorageBin>(entry.TenantId, entry.CompanyId)
            .AnyAsync(p => p.Id == entry.PlaceId && p.Initial, ct);
        var rows = await Rows<StockEntry>(entry.TenantId, entry.CompanyId).Where(e =>
            e.AccountId == entry.AccountId && e.Sequence < entry.Sequence &&
            (e.PlaceId == entry.PlaceId || initial && e.PlaceId == null) &&
            e.Serial == entry.Serial && e.Batch == entry.Batch).OrderBy(e => e.Sequence).ToArrayAsync(ct);
        return Receipts(rows);
    }

    private async Task<string> Consume(StockEntry entry, bool newest, CancellationToken ct) =>
        JsonSerializer.Serialize((await RemainingAt(entry, ct)).Remove(-entry.Delta, newest));

    private static PriceVersion PriceOf(EntryPrice item) =>
        new(item.Revision, Format(item.UnitCost), item.Reason, item.ActorId, item.OccurredAt);

    private async Task ReceiptExists(Guid tenant, Guid company, Guid id, long sequence, CancellationToken ct)
    {
        var receipt = await Rows<StockEntry>(tenant, company)
            .SingleOrDefaultAsync(e => e.AccountId == id && e.Sequence == sequence, ct) ?? throw Missing();
        if (receipt.Action != null || receipt.Delta <= 0 || receipt.Kind == "consign") throw Invalid();
    }

    public Task<PriceVersion[]> Prices(Guid tenant, Guid company, Guid id, long sequence, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            if (!Permissions(actor).Value) throw Forbidden();
            await ReceiptExists(tenant, company, id, sequence, ct);
            var history = await Rows<EntryPrice>(tenant, company).Where(e => e.AccountId == id && e.Sequence == sequence)
                .OrderByDescending(e => e.Revision).ToArrayAsync(ct);
            return history.Select(PriceOf).ToArray();
        }, ct);

    public Task<PriceVersion> Price(Guid tenant, Guid company, Guid id, long sequence,
        SetEntryPrice input, CancellationToken ct) =>
        Scope(tenant, company, "price", async actor =>
        {
            var balance = await Current(tenant, company, id, ct);
            await Writable(tenant, company, actor, balance.Warehouse, ct);
            await ReceiptExists(tenant, company, id, sequence, ct);
            var previous = await Rows<EntryPrice>(tenant, company).Where(e => e.AccountId == id && e.Sequence == sequence)
                .OrderByDescending(e => e.Revision).FirstOrDefaultAsync(ct);
            WarehouseRules.CheckRevision(input.Revision, previous?.Revision ?? 0);
            var cost = Cost(input.UnitCost);
            if (previous?.UnitCost == cost) throw Invalid();
            var value = new EntryPrice(tenant, company, id, sequence, input.Revision + 1,
                cost, Text(input.Reason), actor.UserId, Now);
            db.Add(value);
            await db.SaveChangesAsync(ct);
            return PriceOf(value);
        }, ct);

    public Task<StockValuation> Valuation(Guid tenant, Guid company, Guid id, DateOnly? day, CancellationToken ct) =>
        Scope(tenant, company, "read", async actor =>
        {
            if (!Permissions(actor).Value) throw Forbidden();
            var today = DateOnly.FromDateTime(Now);
            var cutoff = day ?? today;
            if (cutoff > today) throw Invalid();
            var end = cutoff.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var account = await Rows<StockAccount>(tenant, company).SingleOrDefaultAsync(a => a.Id == id, ct)
                ?? throw Missing();
            var first = await (from w in Visible(tenant, company, actor)
                               join p in Rows<StorageBin>(tenant, company) on w.Id equals p.WarehouseId
                               where w.Code == account.Warehouse && p.Initial
                               select (Guid?)p.Id).SingleOrDefaultAsync(ct);
            var entries = await Rows<StockEntry>(tenant, company).Where(e => e.AccountId == id && e.OccurredAt < end)
                .OrderBy(e => e.Sequence).ToArrayAsync(ct);
            var holdings = entries.GroupBy(e => new { Place = e.PlaceId ?? first, e.Serial, e.Batch })
                .SelectMany(group => Receipts(group).Remaining)
                .GroupBy(l => (l.AccountId, l.Sequence))
                .Select(g => new ReceiptShare(g.Key.AccountId, g.Key.Sequence, g.Sum(s => s.Quantity))).ToArray();
            var accounts = holdings.Select(h => h.AccountId).Distinct().ToArray();
            var codes = await Rows<StockAccount>(tenant, company).Where(a => accounts.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Warehouse, ct);
            var prices = Rows<EntryPrice>(tenant, company)
                .Where(e => accounts.Contains(e.AccountId) && e.OccurredAt < end);
            var current = (await prices.Where(e => !prices.Any(p => p.AccountId == e.AccountId &&
                p.Sequence == e.Sequence && p.Revision > e.Revision)).ToArrayAsync(ct))
                .ToDictionary(e => (e.AccountId, e.Sequence));
            var missing = 0m;
            var priced = 0m;
            var layers = new List<PricedLayer>();
            foreach (var layer in holdings)
            {
                var known = codes.TryGetValue(layer.AccountId, out var code);
                var cost = known ? current.GetValueOrDefault((layer.AccountId, layer.Sequence))?.UnitCost : null;
                if (cost.HasValue) priced += layer.Quantity * cost.Value;
                else missing += layer.Quantity;
                layers.Add(new(known ? layer.AccountId : null, code, known ? layer.Sequence : null,
                    Format(layer.Quantity), cost.HasValue ? Format(cost.Value) : null));
            }
            return new StockValuation(cutoff, account.Unit, Format(holdings.Sum(h => h.Quantity)),
                Format(missing), Money(priced), missing == 0 ? Money(priced) : null, layers.ToArray());
        }, ct);
}
